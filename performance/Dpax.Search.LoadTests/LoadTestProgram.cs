using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Dpax.Dtos;
using Dpax.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Dpax.Search.LoadTests;

internal static class LoadTestProgram
{
    public static async Task<int> Main(string[] args)
    {
        string k6Path = Environment.GetEnvironmentVariable(
            "DPAX_K6_PATH"
        ) ?? "k6";
        var versionInfo = new ProcessStartInfo(k6Path)
        {
            RedirectStandardOutput = true,
        };
        versionInfo.ArgumentList.Add("version");
        using var versionProcess = Process.Start(versionInfo)
            ?? throw new InvalidOperationException(
                "Install k6 or set DPAX_K6_PATH to its executable."
            );
        string k6Version = (
            await versionProcess.StandardOutput.ReadToEndAsync()
        ).Trim();
        await versionProcess.WaitForExitAsync();
        if (versionProcess.ExitCode != 0)
            throw new InvalidOperationException(
                "Unable to run k6. Install k6 or set DPAX_K6_PATH."
            );
        Console.WriteLine(k6Version);
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            repository is not null
            && !File.Exists(
                Path.Combine(repository.FullName, "Dpax.slnx")
            )
        )
            repository = repository.Parent;
        string repositoryRoot = repository?.FullName
            ?? throw new InvalidOperationException(
                "Run this project from a checkout containing Dpax.slnx."
            );
        int[] sizes = ReadNumbers(
            "DPAX_LOAD_SIZES",
            "1000,10000,50000",
            100
        );
        int[] users = ReadNumbers("DPAX_LOAD_USERS", "1,8,32", 1);
        int seconds = ReadNumbers("DPAX_LOAD_SECONDS", "20", 5)
            .Single();
        int warmupSeconds = ReadNumbers(
                "DPAX_LOAD_WARMUP_SECONDS",
                "5",
                1
            )
            .Single();
        string reportRoot = Path.GetFullPath(
            Path.Combine(
                repositoryRoot,
                "artifacts",
                "search-load-tests",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")
                    + "-"
                    + Guid.NewGuid().ToString("N")[..8]
            )
        );
        Directory.CreateDirectory(reportRoot);
        string combinedReport = Path.Combine(reportRoot, "summary.csv");
        await File.WriteAllTextAsync(
            combinedReport,
            "packages,users,query,requests,failures,rps,mean_ms,p50_ms,p95_ms,p99_ms,max_ms"
                + Environment.NewLine
        );
        Console.WriteLine(
            $"Reports and isolated databases: {reportRoot}"
        );
        await File.WriteAllTextAsync(
            Path.Combine(reportRoot, "run.json"),
            JsonSerializer.Serialize(
                new
                {
                    Sizes = sizes,
                    Users = users,
                    DurationSeconds = seconds,
                    WarmupSeconds = warmupSeconds,
                    Runtime = RuntimeInformation.FrameworkDescription,
                    OS = RuntimeInformation.OSDescription,
                    Environment.ProcessorCount,
                    K6Version = k6Version,
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );

        bool failed = false;
        foreach (int size in sizes)
        {
            string datasetDirectory = Path.Combine(
                reportRoot,
                $"packages-{size}"
            );
            Directory.CreateDirectory(datasetDirectory);
            string connectionString =
                $"Data Source={Path.Combine(datasetDirectory, "search.db")}";
            await using var factory =
                new WebApplicationFactory<global::Program>().WithWebHostBuilder(
                    builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseContentRoot(
                            Path.Combine(repositoryRoot, "src", "Dpax")
                        );
                        builder.UseSetting(
                            "ConnectionStrings:Dpax",
                            connectionString
                        );
                        builder.UseSetting(
                            "Storage:RootPath",
                            Path.Combine(datasetDirectory, "storage")
                        );
                        builder.ConfigureLogging(logging =>
                            logging.ClearProviders()
                        );
                    }
                );
            factory.UseKestrel(0);
            factory.ClientOptions.AllowAutoRedirect = false;
            using var client = factory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);

            await using (
                var scope = factory.Services.CreateAsyncScope()
            )
            {
                var database =
                    scope.ServiceProvider.GetRequiredService<DpaxDbContext>();
                Console.WriteLine(
                    $"Seeding {size:N0} packages / {size * 5:N0} versions..."
                );
                await SearchDataset.SeedAsync(database, size);
            }

            var searches = new[]
            {
                new SearchCase("browse", "?take=20", size, 20),
                new SearchCase(
                    "selective",
                    "?q=bench.package.000001&take=20",
                    1,
                    1
                ),
                new SearchCase(
                    "common_term",
                    "?q=logging&take=20",
                    (size + 9) / 10,
                    Math.Min(20, (size + 9) / 10)
                ),
                new SearchCase(
                    "no_match",
                    "?q=missing-package&take=20",
                    0,
                    0
                ),
                new SearchCase(
                    "deep_page",
                    $"?skip={size / 2}&take=20",
                    size,
                    20
                ),
                new SearchCase(
                    "prerelease",
                    "?prerelease=true&take=20",
                    size,
                    20
                ),
            };

            // Fail before collecting timings if routing, schema, or response contents are wrong.
            foreach (var search in searches)
            {
                await ValidateAsync(client, search);
            }

            foreach (int concurrency in users)
            {
                string reportDirectory = Path.Combine(
                    datasetDirectory,
                    $"users-{concurrency}"
                );
                Directory.CreateDirectory(reportDirectory);
                Console.WriteLine(
                    $"Measuring {size:N0} packages with {concurrency} concurrent users..."
                );
                var startInfo = new ProcessStartInfo(k6Path)
                {
                    WorkingDirectory = reportDirectory,
                };
                startInfo.ArgumentList.Add("run");
                startInfo.ArgumentList.Add(
                    Path.Combine(AppContext.BaseDirectory, "search.js")
                );
                startInfo.Environment["K6_NO_USAGE_REPORT"] = "true";
                startInfo.Environment["DPAX_LOAD_BASE_URL"] = client
                    .BaseAddress!.ToString()
                    .TrimEnd('/');
                startInfo.Environment["DPAX_LOAD_CASES"] =
                    JsonSerializer.Serialize(
                        searches,
                        JsonSerializerOptions.Web
                    );
                startInfo.Environment["DPAX_LOAD_USERS"] =
                    concurrency.ToString();
                startInfo.Environment["DPAX_LOAD_SECONDS"] =
                    seconds.ToString();
                startInfo.Environment["DPAX_LOAD_WARMUP_SECONDS"] =
                    warmupSeconds.ToString();
                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException(
                        "Unable to start k6."
                    );
                await process.WaitForExitAsync();
                failed |= process.ExitCode != 0;
                string summaryPath = Path.Combine(
                    reportDirectory,
                    "summary.csv"
                );
                if (File.Exists(summaryPath))
                {
                    var rows = await File.ReadAllLinesAsync(
                        summaryPath
                    );
                    await File.AppendAllLinesAsync(
                        combinedReport,
                        rows.Skip(1)
                            .Where(row => row.Length > 0)
                            .Select(row =>
                                $"{size},{concurrency},{row}"
                            )
                    );
                }
                else
                {
                    Console.Error.WriteLine(
                        $"Missing k6 report: {summaryPath}"
                    );
                    failed = true;
                }
            }
        }

        Console.WriteLine($"Finished. Reports: {reportRoot}");
        return failed ? 1 : 0;
    }

    private static async Task ValidateAsync(
        HttpClient client,
        SearchCase search
    )
    {
        using var response = await client.GetAsync(
            "/v3/search" + search.Parameters
        );
        byte[] content = await response.Content.ReadAsByteArrayAsync();
        response.EnsureSuccessStatusCode();

        var result = JsonSerializer.Deserialize<SearchResponseDto>(
            content,
            JsonSerializerOptions.Web
        );
        if (
            result is null
            || result.TotalHits != search.TotalHits
            || result.Data.Count != search.PageSize
        )
            throw new InvalidOperationException(
                $"Preflight failed for {search.Name}: unexpected totalHits or page size."
            );
    }

    private static int[] ReadNumbers(
        string name,
        string fallback,
        int minimum
    )
    {
        var numbers = (
            Environment.GetEnvironmentVariable(name) ?? fallback
        )
            .Split(',', StringSplitOptions.TrimEntries)
            .Select(int.Parse)
            .Distinct()
            .ToArray();
        if (
            numbers.Length == 0
            || numbers.Any(number => number < minimum)
        )
            throw new ArgumentException(
                $"{name} must contain integers greater than or equal to {minimum}."
            );
        return numbers;
    }

    private sealed record SearchCase(
        string Name,
        string Parameters,
        int TotalHits,
        int PageSize
    );
}
