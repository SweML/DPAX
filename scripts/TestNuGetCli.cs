#:property TargetFramework=net11.0
#:property PublishAot=false

using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

string root = Directory.GetCurrentDirectory();
string serverDll = Path.Combine(root, "src/Dpax/bin/Release/net11.0/Dpax.dll");
if (!File.Exists(serverDll))
    throw new InvalidOperationException(
        "Run dotnet build src/Dpax -c Release from the repository root first."
    );

string artifacts = Directory.CreateDirectory(Path.Combine(root, "artifacts/nuget-cli")).FullName;
string workspace = Directory
    .CreateDirectory(Path.Combine(artifacts, $"run-{Guid.NewGuid():N}"))
    .FullName;
Console.WriteLine($"Run files: {workspace}");

string config = Path.Combine(workspace, "NuGet.Config");
string apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
foreach (string name in new[] { "simplelib.csproj", "Class1.cs" })
    File.Copy(Path.Combine(root, "Resources/simplelib", name), Path.Combine(workspace, name));

File.WriteAllText(
    config,
    "<configuration><packageSources><clear /></packageSources></configuration>"
);
await RunDotnetAsync("restore", "simplelib.csproj", "--configfile", config);
await RunDotnetAsync(
    "pack",
    "simplelib.csproj",
    "-c",
    "Release",
    "--no-restore",
    "--include-symbols",
    "-p:SymbolPackageFormat=snupkg",
    "-o",
    workspace
);

string advisories = Path.Combine(workspace, "advisories.json");
File.WriteAllText(
    advisories,
    """
    {
      "dpax.simplelib": [
        { "url": "https://dpax.example.test/advisory", "severity": 1, "versions": "[1.0.0]" }
      ]
    }
    """
);
var serverStart = DotnetStartInfo(Path.Combine(root, "src/Dpax"), serverDll);
serverStart.RedirectStandardOutput = true;
serverStart.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
serverStart.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
serverStart.Environment["DOTNET_ENVIRONMENT"] = "Production";
serverStart.Environment["ConnectionStrings__Dpax"] =
    $"Data Source={Path.Combine(workspace, "feed.db")}";
serverStart.Environment["Storage__RootPath"] = Path.Combine(workspace, "storage");
serverStart.Environment["Publishing__ApiKey"] = apiKey;
serverStart.Environment["VulnerabilityInfo__AdvisoryFile"] = advisories;
serverStart.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";

string logPath = Path.Combine(workspace, "server.log");
using var log = new StreamWriter(logPath) { AutoFlush = true };
using var server = new Process { StartInfo = serverStart };
var address = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
server.OutputDataReceived += (_, output) =>
{
    const string listening = "Now listening on: ";
    if (output.Data is not { } line)
        return;

    log.WriteLine(line);
    int start = line.IndexOf(listening, StringComparison.Ordinal);
    if (
        start >= 0
        && Uri.TryCreate(line[(start + listening.Length)..].Trim(), UriKind.Absolute, out var uri)
    )
        address.TrySetResult(uri);
};

server.Start();
try
{
    server.BeginOutputReadLine();
    Task stopped = server.WaitForExitAsync();
    if (
        await Task.WhenAny(address.Task, stopped, Task.Delay(TimeSpan.FromSeconds(30)))
        != address.Task
    )
        throw new InvalidOperationException($"Dpax did not start. See {logPath}.");

    await VerifyFeedAsync(await address.Task);
}
finally
{
    StopProcess(server);
}

Console.WriteLine(
    "Verified NuGet CLI package and symbol push, discovery, transitive restore after unlisting, NuGet Audit, and relisting."
);

async Task VerifyFeedAsync(Uri address)
{
    var indexUrl = new Uri(address, "/v3/index.json");
    File.WriteAllText(
        config,
        $"""
        <configuration>
          <packageSources>
            <clear />
            <add key="Dpax" value="{indexUrl}" allowInsecureConnections="true" />
          </packageSources>
          <auditSources>
            <clear />
            <add key="Dpax" value="{indexUrl}" allowInsecureConnections="true" />
          </auditSources>
        </configuration>
        """
    );

    const string archive = "Dpax.SimpleLib.1.0.0.nupkg";
    await RunDotnetAsync("nuget", "push", archive, "--source", "Dpax");

    string dependent = WriteProject(
        "Dependent",
        """
        <PropertyGroup>
          <TargetFramework>net11.0</TargetFramework>
          <PackageId>Dpax.Dependent</PackageId>
        </PropertyGroup>
        """
    );
    await RunDotnetAsync("package", "add", "Dpax.SimpleLib", "--project", dependent);
    await RunDotnetAsync("pack", dependent, "-c", "Release", "--no-restore", "-o", workspace);
    await RunDotnetAsync("nuget", "push", "Dpax.Dependent.1.0.0.nupkg", "--source", "Dpax");

    using var http = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(10) };
    const string symbolArchive = "Dpax.SimpleLib.1.0.0.snupkg";
    byte[] symbols = await http.GetByteArrayAsync(
        "/v3/flatcontainer/dpax.simplelib/1.0.0/dpax.simplelib.1.0.0.snupkg"
    );
    if (!symbols.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(workspace, symbolArchive))))
        throw new InvalidOperationException(
            "The downloaded symbols differ from the original archive."
        );

    await ExpectSearchHitsAsync(http, 1, "after publishing");
    await RunDotnetAsync(
        "nuget",
        "delete",
        "Dpax.SimpleLib",
        "1.0.0",
        "--source",
        "Dpax",
        "--non-interactive"
    );
    await ExpectSearchHitsAsync(http, 0, "after unlisting");

    string consumer = WriteProject(
        "Consumer",
        """
        <PropertyGroup>
          <TargetFramework>net11.0</TargetFramework>
        </PropertyGroup>
        <ItemGroup>
          <PackageReference Include="Dpax.Dependent" Version="1.0.0" />
        </ItemGroup>
        """
    );
    string restoreCache = Path.Combine(workspace, "transitive-packages");
    await RunDotnetAsync(
        "restore",
        consumer,
        "--configfile",
        config,
        "--packages",
        restoreCache,
        "--no-http-cache",
        "-p:NuGetAudit=true",
        "-p:NuGetAuditMode=all"
    );
    byte[] original = File.ReadAllBytes(Path.Combine(workspace, archive));
    byte[] restored = File.ReadAllBytes(
        Path.Combine(restoreCache, "dpax.simplelib/1.0.0/dpax.simplelib.1.0.0.nupkg")
    );
    if (!original.AsSpan().SequenceEqual(restored))
        throw new InvalidOperationException(
            "The restored package differs from the original archive."
        );
    string assets = Path.Combine(Path.GetDirectoryName(consumer)!, "obj", "project.assets.json");
    using var restoredAssets = JsonDocument.Parse(File.ReadAllBytes(assets));
    if (
        !restoredAssets.RootElement.TryGetProperty("logs", out var logs)
        || !logs.EnumerateArray().Any(log => log.GetProperty("code").GetString() == "NU1902")
    )
        throw new InvalidOperationException("NuGet Audit did not report the configured advisory.");

    using var relist = new HttpRequestMessage(HttpMethod.Post, "/v3/package/dpax.simplelib/1.0.0");
    relist.Headers.Add("X-NuGet-ApiKey", apiKey);
    using var response = await http.SendAsync(relist);
    if (response.StatusCode != HttpStatusCode.OK)
        throw new InvalidOperationException($"Relist returned HTTP {(int)response.StatusCode}.");

    await ExpectSearchHitsAsync(http, 1, "after relisting");
}

string WriteProject(string name, string body)
{
    string path = Path.Combine(
        Directory.CreateDirectory(Path.Combine(workspace, name)).FullName,
        name + ".csproj"
    );
    File.WriteAllText(path, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n{body}\n</Project>");
    return path;
}

async Task RunDotnetAsync(params string[] arguments)
{
    Console.WriteLine($"> dotnet {string.Join(' ', arguments)}");
    var start = DotnetStartInfo(workspace, arguments);
    start.Environment["NUGET_HTTP_CACHE_PATH"] = Path.Combine(workspace, "http-cache");
    start.Environment["NUGET_PACKAGES"] = Path.Combine(workspace, "packages");
    start.Environment.Remove("NuGetPackageSourceCredentials_Dpax");
    start.Environment.Remove("NUGET_API_KEY");
    start.Environment.Remove("NUGET_SYMBOL_API_KEY");
    if (arguments is ["nuget", "push", ..])
    {
        start.Environment["NUGET_API_KEY"] = apiKey;
        start.Environment["NUGET_SYMBOL_API_KEY"] = apiKey;
    }
    if (arguments is ["nuget", "delete", ..])
    {
        start.ArgumentList.Add("--api-key");
        start.ArgumentList.Add(apiKey);
    }
    using var process = Process.Start(start)!;
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    try
    {
        await process.WaitForExitAsync(timeout.Token);
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"dotnet {arguments[0]} exited with code {process.ExitCode}."
            );
    }
    catch (OperationCanceledException) when (timeout.IsCancellationRequested)
    {
        StopProcess(process);
        throw new TimeoutException($"dotnet {arguments[0]} did not finish in two minutes.");
    }
}

static ProcessStartInfo DotnetStartInfo(string directory, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = directory,
        UseShellExecute = false,
    };
    foreach (string argument in arguments)
        start.ArgumentList.Add(argument);
    return start;
}

static void StopProcess(Process process)
{
    try
    {
        if (!process.HasExited)
            process.Kill(entireProcessTree: true);
    }
    catch (InvalidOperationException) when (process.HasExited) { }
    process.WaitForExit();
}

static async Task ExpectSearchHitsAsync(HttpClient http, int expected, string stage)
{
    using var result = JsonDocument.Parse(await http.GetStringAsync("/v3/search?q=dpax.simplelib"));
    int actual = result.RootElement.GetProperty("totalHits").GetInt32();
    if (actual != expected)
        throw new InvalidOperationException(
            $"Expected {expected} search hits {stage}, got {actual}."
        );
}
