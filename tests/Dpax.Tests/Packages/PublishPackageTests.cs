using System.Data.Common;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Dpax.Configuration;
using Dpax.Features.Packages;
using Dpax.NuGet.Contracts;
using Dpax.NuGet.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Results;
using Dpax.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dpax.Tests.Packages;

public sealed class PublishPackageTests : IDisposable
{
    private const string ApiKey = "test-publishing-key";
    private const string ApiKeyHeader = "X-NuGet-ApiKey";
    private readonly DirectoryInfo _directory =
        Directory.CreateTempSubdirectory("Dpax.Publish.Tests.");
    private readonly DirectoryInfo _databaseDirectory =
        Directory.CreateTempSubdirectory("Dpax.Publish.Database.Tests.");
    private readonly string _connectionString;
    private readonly DpaxDbContext _database;
    private readonly FileSystemStorageService _storage;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;
    private CancellationToken Ct => TestContext.Current.CancellationToken;
    private FileInfo[] StoredFiles =>
        _directory.GetFiles("*", SearchOption.AllDirectories);

    public PublishPackageTests()
    {
        _connectionString =
            $"Data Source={Path.Combine(_databaseDirectory.FullName, "dpax.db")};Pooling=False";
        _database = CreateDatabase();
        _storage = new FileSystemStorageService(
            NullLogger<FileSystemStorageService>.Instance,
            _directory.FullName
        );
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
            builder =>
            {
                builder.UseSetting("ConnectionStrings:Dpax", _connectionString);
                builder.UseSetting("Publishing:ApiKey", ApiKey);
                builder.ConfigureAppConfiguration(
                    (_, configuration) =>
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?>
                            {
                                ["AdminBootstrap:Email"] = "",
                                ["AdminBootstrap:Password"] = "",
                                ["AdminBootstrap:GeneratePassword"] = "false",
                            }
                        )
                );
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IStorageService>();
                    services.AddSingleton<IStorageService>(_storage);
                });
            }
        );
        _client = CreateHttpsClient(_factory);
    }

    [Fact]
    public async Task PackageRegistry_ReturnsSummaryAndVersionDetailsSeparately()
    {
        var listedPackage = new Package
        {
            NormalizedId = "example",
            DisplayId = "Example",
            Versions =
            [
                CreateVersion("1.9.0"),
                CreateVersion("1.10.0"),
                CreateVersion("2.0.0", listed: false),
            ],
        };
        _database.Packages.AddRange(
            listedPackage,
            new Package
            {
                NormalizedId = "hidden",
                DisplayId = "Hidden",
                Versions = [CreateVersion("1.0.0", listed: false)],
            }
        );
        await _database.SaveChangesAsync(Ct);

        const string email = "reader@example.com";
        const string password = "Test-password1!";
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<
            UserManager<IdentityUser>
        >();
        var user = new IdentityUser(email) { Email = email };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);

        using var login = await _client.PostAsJsonAsync(
            "/identity/login?useCookies=true",
            new { email, password },
            Ct
        );
        login.EnsureSuccessStatusCode();

        using var packages = JsonDocument.Parse(
            await _client.GetStringAsync("/packages", Ct)
        );
        var index = packages.RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, index.Length);
        Assert.Equal(
            JsonValueKind.Null,
            index[1].GetProperty("version").ValueKind
        );
        var summary = index[0].GetProperty("version");
        Assert.Equal(4, summary.EnumerateObject().Count());
        Assert.Equal("1.10.0", summary.GetProperty("version").GetString());
        Assert.NotEqual(
            default,
            summary.GetProperty("publishedAtUtc").GetDateTimeOffset()
        );

        using var packageDocument = JsonDocument.Parse(
            await _client.GetStringAsync($"/packages/{listedPackage.Id}", Ct)
        );
        var package = packageDocument.RootElement;
        Assert.Equal(listedPackage.Id, package.GetProperty("id").GetGuid());
        Assert.Equal("Example", package.GetProperty("name").GetString());

        var latest = package.GetProperty("version");
        Assert.Equal(
            "1.10.0",
            latest.GetProperty("normalizedVersion").GetString()
        );
        Assert.Equal(
            "Author of 1.10.0",
            latest.GetProperty("authors").GetString()
        );
        Assert.Equal("Example 1.10.0", latest.GetProperty("title").GetString());
        Assert.Equal(
            "Example package",
            latest.GetProperty("description").GetString()
        );
        Assert.Equal("tag1.10.0", latest.GetProperty("tags").GetString());

        var unlistedPackageId = index[1].GetProperty("id").GetGuid();
        using var unlistedPackage = JsonDocument.Parse(
            await _client.GetStringAsync($"/packages/{unlistedPackageId}", Ct)
        );
        Assert.Equal(
            JsonValueKind.Null,
            unlistedPackage.RootElement.GetProperty("version").ValueKind
        );

        using var versions = JsonDocument.Parse(
            await _client.GetStringAsync(
                $"/packages/{listedPackage.Id}/versions",
                Ct
            )
        );
        Assert.Collection(
            versions.RootElement.EnumerateArray(),
            version => AssertVersion(version, "2.0.0", listed: false),
            version => AssertVersion(version, "1.10.0", listed: true),
            version => AssertVersion(version, "1.9.0", listed: true)
        );

        Assert.Equal(
            versions.RootElement[1].GetProperty("id").GetGuid(),
            latest.GetProperty("id").GetGuid()
        );
        var unlistedVersionId = versions
            .RootElement[0]
            .GetProperty("id")
            .GetGuid();
        using var details = JsonDocument.Parse(
            await _client.GetStringAsync(
                $"/packages/{listedPackage.Id}/versions/{unlistedVersionId}",
                Ct
            )
        );
        Assert.Equal(
            "Example package",
            details.RootElement.GetProperty("description").GetString()
        );
        Assert.False(details.RootElement.GetProperty("isListed").GetBoolean());
        Assert.Equal(
            "Example",
            details.RootElement.GetProperty("packageName").GetString()
        );
        Assert.False(details.RootElement.TryGetProperty("title", out _));
        Assert.False(details.RootElement.TryGetProperty("authors", out _));

        static void AssertVersion(
            JsonElement version,
            string normalizedVersion,
            bool listed
        )
        {
            Assert.Equal(
                normalizedVersion,
                version.GetProperty("version").GetString()
            );
            Assert.Equal(listed, version.GetProperty("isListed").GetBoolean());
            Assert.Equal(5, version.EnumerateObject().Count());
            Assert.NotEqual(
                default,
                version.GetProperty("publishedAtUtc").GetDateTimeOffset()
            );
            Assert.Equal(0, version.GetProperty("downloadCount").GetInt64());
        }

        static PackageVersion CreateVersion(
            string version,
            bool listed = true
        ) =>
            new()
            {
                Version = version,
                NormalizedVersion = version,
                Authors = $"Author of {version}",
                Title = $"Example {version}",
                Description = "Example package",
                Tags = $"tag{version}",
                IsListed = listed,
            };
    }

    [Fact]
    public async Task PackageRegistry_OnlyAdminsCanSetVersionListing()
    {
        var version = new PackageVersion
        {
            Version = "1.0.0",
            NormalizedVersion = "1.0.0",
            Authors = "Example author",
            Description = "Example package",
        };
        var package = new Package
        {
            NormalizedId = "example",
            DisplayId = "Example",
            Versions = [version],
        };
        _database.Packages.Add(package);
        await _database.SaveChangesAsync(Ct);

        var path = $"/packages/{package.Id}/versions/{version.Id}";
        _client.DefaultRequestHeaders.Remove(ApiKeyHeader);
        using var anonymous = await _client.PatchAsJsonAsync(
            path,
            new { isListed = false },
            Ct
        );
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        const string password = "Test-password1!";
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<
            UserManager<IdentityUser>
        >();
        var roles = scope.ServiceProvider.GetRequiredService<
            RoleManager<IdentityRole>
        >();
        Assert.True(
            (await roles.CreateAsync(new IdentityRole("Admin"))).Succeeded
        );

        const string email = "manager@example.com";
        var user = new IdentityUser(email) { Email = email };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        await SignInAsync();
        using (
            var session = JsonDocument.Parse(
                await _client.GetStringAsync("/identity/me", Ct)
            )
        )
            Assert.False(
                session.RootElement.GetProperty("isAdmin").GetBoolean()
            );

        using var forbidden = await _client.PatchAsJsonAsync(
            path,
            new { isListed = false },
            Ct
        );
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        Assert.True((await users.AddToRoleAsync(user, "Admin")).Succeeded);
        await SignInAsync();
        using (
            var session = JsonDocument.Parse(
                await _client.GetStringAsync("/identity/me", Ct)
            )
        )
            Assert.True(
                session.RootElement.GetProperty("isAdmin").GetBoolean()
            );

        using var invalid = await _client.PatchAsJsonAsync(path, new { }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var missing = await _client.PatchAsJsonAsync(
            $"/packages/{Guid.NewGuid()}/versions/{version.Id}",
            new { isListed = false },
            Ct
        );
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.True(await IsListedAsync());

        await SetListingAsync(false);
        await SetListingAsync(false);
        Assert.False(await IsListedAsync());

        await SetListingAsync(true);
        Assert.True(await IsListedAsync());

        async Task SignInAsync()
        {
            using var response = await _client.PostAsJsonAsync(
                "/identity/login?useCookies=true",
                new { email, password },
                Ct
            );
            response.EnsureSuccessStatusCode();
        }

        async Task SetListingAsync(bool isListed)
        {
            using var response = await _client.PatchAsJsonAsync(
                path,
                new { isListed },
                Ct
            );
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Task<bool> IsListedAsync() =>
            _database
                .PackageVersions.Where(row => row.Id == version.Id)
                .Select(row => row.IsListed)
                .SingleAsync(Ct);
    }

    [Fact]
    public async Task OpenApi_DescribesNuGetAndIdentityOperations()
    {
        using var document = await _client.GetFromJsonAsync<JsonDocument>(
            "/openapi/v1.json",
            Ct
        );
        Assert.NotNull(document);

        var paths = document.RootElement.GetProperty("paths");
        Assert.False(paths.TryGetProperty("/", out _));
        Assert.False(paths.TryGetProperty("/health", out _));

        foreach (var route in paths.EnumerateObject())
        {
            foreach (var operation in route.Value.EnumerateObject())
            {
                Assert.True(
                    operation.Value.TryGetProperty("summary", out _)
                        && operation.Value.TryGetProperty("description", out _),
                    $"Missing documentation for {operation.Name} {route.Name}."
                );
            }
        }

        var publish = paths.GetProperty("/v3/package").GetProperty("put");
        Assert.True(
            publish
                .GetProperty("security")[0]
                .TryGetProperty("NuGetApiKey", out _)
        );
        Assert.True(
            publish
                .GetProperty("requestBody")
                .GetProperty("content")
                .TryGetProperty("multipart/form-data", out _)
        );

        var package = paths.GetProperty(
            "/v3/flatcontainer/{id}/{version}/{fileName}"
        );
        var content = package
            .GetProperty("get")
            .GetProperty("responses")
            .GetProperty("200")
            .GetProperty("content");
        Assert.True(content.TryGetProperty("application/octet-stream", out _));
        Assert.True(content.TryGetProperty("application/xml", out _));
        Assert.False(
            package
                .GetProperty("head")
                .GetProperty("responses")
                .GetProperty("200")
                .TryGetProperty("content", out _)
        );

        var login = paths.GetProperty("/identity/login").GetProperty("post");
        Assert.True(login.TryGetProperty("requestBody", out _));
        var me = paths.GetProperty("/identity/me").GetProperty("get");
        Assert.True(
            me.GetProperty("security")[0]
                .TryGetProperty("IdentityCookie", out _)
        );
        Assert.True(
            me.GetProperty("security")[1]
                .TryGetProperty("IdentityBearer", out _)
        );
        Assert.True(
            me.GetProperty("responses")
                .GetProperty("200")
                .TryGetProperty("content", out _)
        );
    }

    [Theory]
    [InlineData("PUT", "/v3/package", null)]
    [InlineData("PUT", "/v3/package", "invalid")]
    [InlineData("DELETE", "/v3/package/example/1.0.0", null)]
    [InlineData("DELETE", "/v3/package/example/1.0.0", "invalid")]
    [InlineData("POST", "/v3/package/example/1.0.0", null)]
    [InlineData("POST", "/v3/package/example/1.0.0", "invalid")]
    public async Task PackageWrite_RequiresValidKey(
        string method,
        string path,
        string? key
    )
    {
        _client.DefaultRequestHeaders.Remove(ApiKeyHeader);
        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            path
        );
        if (key is not null)
            request.Headers.Add(ApiKeyHeader, key);

        using var response = await _client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task Publish_WithNoConfiguredKey_DeniesWrites()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Publishing:ApiKey", "")
        );
        using var client = CreateHttpsClient(factory);
        using var body = CreateUpload(CreatePackage());

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task PackageListing_UnknownVersion_ReturnsNotFound()
    {
        const string path = "/v3/package/example/1.0.0";
        using var unlist = await _client.DeleteAsync(path, Ct);
        using var relist = await _client.PostAsync(path, null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, unlist.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, relist.StatusCode);
    }

    [Fact]
    public async Task PackageRead_CompressesOnlyRegistrationResponsesWhenRequested()
    {
        using var body = CreateUpload(CreatePackage());
        using var published = await _client.PutAsync("/v3/package", body, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        using var registrationRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/v3/registration/example/index.json"
        );
        registrationRequest.Headers.AcceptEncoding.ParseAdd("gzip");
        using var registration = await _client.SendAsync(
            registrationRequest,
            Ct
        );
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
        Assert.Equal(
            "gzip",
            Assert.Single(registration.Content.Headers.ContentEncoding)
        );
        using var gzip = new GZipStream(
            await registration.Content.ReadAsStreamAsync(Ct),
            CompressionMode.Decompress
        );
        using var index = await JsonDocument.ParseAsync(
            gzip,
            cancellationToken: Ct
        );
        Assert.Equal(1, index.RootElement.GetProperty("count").GetInt32());

        using var versionsRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/v3/flatcontainer/example/index.json"
        );
        versionsRequest.Headers.AcceptEncoding.ParseAdd("gzip");
        using var versions = await _client.SendAsync(versionsRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, versions.StatusCode);
        Assert.Empty(versions.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task PublishedPackage_CanBeDiscoveredAndDownloadedAfterUnlisting()
    {
        byte[] package = CreatePackage(
            Manifest("Example", "1.0.0-beta.1+build")
        );
        using var body = CreateUpload(package);
        using var published = await _client.PutAsync("/v3/package", body, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        const string listingPath = "/v3/package/EXAMPLE/1.0.0-beta.1";
        const string searchPath =
            "/v3/search?q=example&prerelease=true&semVerLevel=2.0.0";
        const string autocompleteOptions = "&prerelease=true&semVerLevel=2.0.0";
        const string autocompleteIds =
            "/v3/autocomplete?q=example" + autocompleteOptions;
        const string autocompleteVersions =
            "/v3/autocomplete?id=example" + autocompleteOptions;
        await AssertSearchHitsAsync(searchPath, 1);
        await AssertSearchHitsAsync(autocompleteIds, 1);
        using var unlisted = await _client.DeleteAsync(listingPath, Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlisted.StatusCode);
        using var unlistedAgain = await _client.DeleteAsync(listingPath, Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlistedAgain.StatusCode);
        await AssertSearchHitsAsync(searchPath, 0);
        await AssertSearchHitsAsync(autocompleteIds, 0);
        var hiddenVersions =
            await _client.GetFromJsonAsync<AutocompleteResponseDto>(
                autocompleteVersions,
                Ct
            );
        Assert.NotNull(hiddenVersions);
        Assert.Empty(hiddenVersions.Data);

        const string prefix = "/v3/flatcontainer/example";
        const string versionPath = prefix + "/1.0.0-beta.1";
        const string download = versionPath + "/example.1.0.0-beta.1.nupkg";

        using var versions = JsonDocument.Parse(
            await _client.GetStringAsync(prefix + "/index.json", Ct)
        );
        Assert.Equal(
            "1.0.0-beta.1",
            versions.RootElement.GetProperty("versions")[0].GetString()
        );

        using var registration = JsonDocument.Parse(
            await _client.GetStringAsync(
                "/v3/registration/example/index.json",
                Ct
            )
        );
        var item = registration
            .RootElement.GetProperty("items")[0]
            .GetProperty("items")[0];
        using var leaf = JsonDocument.Parse(
            await _client.GetStringAsync(
                item.GetProperty("@id").GetString(),
                Ct
            )
        );
        Assert.False(leaf.RootElement.GetProperty("listed").GetBoolean());
        Assert.Equal(
            "https://localhost" + download,
            leaf.RootElement.GetProperty("packageContent").GetString()
        );
        Assert.Equal(
            "1.0.0-beta.1+build",
            item.GetProperty("catalogEntry").GetProperty("version").GetString()
        );

        using var headRequest = new HttpRequestMessage(
            HttpMethod.Head,
            download
        );
        using var head = await _client.SendAsync(headRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(package.LongLength, head.Content.Headers.ContentLength);
        string manifest = await _client.GetStringAsync(
            versionPath + "/example.nuspec",
            Ct
        );
        Assert.Equal(
            "1.0.0-beta.1+build",
            XDocument
                .Parse(manifest)
                .Root?.Element("metadata")
                ?.Element("version")
                ?.Value
        );
        using var wrongFile = await _client.GetAsync(
            versionPath + "/wrong.nupkg",
            Ct
        );
        Assert.Equal(HttpStatusCode.NotFound, wrongFile.StatusCode);
        Assert.Equal(
            0,
            await _database
                .PackageVersions.Select(version => version.DownloadCount)
                .SingleAsync(Ct)
        );

        var downloads = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    _client.GetByteArrayAsync(
                        leaf.RootElement.GetProperty("packageContent")
                            .GetString(),
                        Ct
                    )
                )
        );
        Assert.All(downloads, bytes => Assert.Equal(package, bytes));
        using var relisted = await _client.PostAsync(listingPath, null, Ct);
        Assert.Equal(HttpStatusCode.OK, relisted.StatusCode);
        using var relistedAgain = await _client.PostAsync(
            listingPath,
            null,
            Ct
        );
        Assert.Equal(HttpStatusCode.OK, relistedAgain.StatusCode);
        await AssertSearchHitsAsync(searchPath, 1);
        await AssertSearchHitsAsync(autocompleteIds, 1);
        var listedVersions =
            await _client.GetFromJsonAsync<AutocompleteResponseDto>(
                autocompleteVersions,
                Ct
            );
        Assert.NotNull(listedVersions);
        Assert.Equal("1.0.0-beta.1+build", Assert.Single(listedVersions.Data));
        Assert.Equal(
            4,
            await _database
                .PackageVersions.Select(version => version.DownloadCount)
                .SingleAsync(Ct)
        );
    }

    [Theory]
    [InlineData("/v3/registration/missing/index.json")]
    [InlineData("/v3/registration/missing/1.0.0.json")]
    [InlineData("/v3/flatcontainer/missing/index.json")]
    [InlineData("/v3/flatcontainer/missing/1.0.0/missing.1.0.0.nupkg")]
    public async Task PackageRead_UnknownPackage_ReturnsNotFound(string path)
    {
        using var response = await _client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Search_PackageTypesAreIndexedOnPublish()
    {
        const string manifest = """
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>Example</id><version>1.0.0</version>
                <packageTypes><packageType name="DotnetTool" /><packageType name="Custom" /></packageTypes>
              </metadata>
            </package>
            """;
        using var upload = CreateUpload(CreatePackage(manifest));
        using var publish = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, publish.StatusCode);

        const string path = "/v3/search?packageType=dotnettool";
        var result = await _client.GetFromJsonAsync<SearchResponseDto>(
            path,
            Ct
        );
        Assert.NotNull(result);
        Assert.Equal(
            ["DotnetTool", "Custom"],
            Assert.Single(result.Data).PackageTypes.Select(type => type.Name)
        );
    }

    [Fact]
    public async Task Publish_ValidPackage_PreservesAllBytesAndRemovesTemporaryObjects()
    {
        byte[] package = CreatePackage();
        using var body = CreateUpload(package);

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            package,
            await File.ReadAllBytesAsync(
                Path.Combine(
                    _directory.FullName,
                    "packages/example/1.0.0/package.nupkg"
                ),
                Ct
            )
        );
        Assert.Single(StoredFiles);
        var storedVersion = await _database
            .PackageVersions.Include(version => version.Package)
            .SingleAsync(Ct);
        Assert.Equal("example", storedVersion.Package.NormalizedId);
        Assert.Equal("Example", storedVersion.Package.DisplayId);
        Assert.Equal("1.0.0", storedVersion.NormalizedVersion);
        Assert.Equal("Dpax", storedVersion.Authors);
        Assert.Equal("Test package.", storedVersion.Description);
        Assert.True(storedVersion.IsListed);
        Assert.Equal(package.LongLength, storedVersion.PackageSizeBytes);
    }

    [Theory]
    [InlineData("not a zip", false)]
    [InlineData("<package>", true)]
    [InlineData(
        "<package><metadata><version>1.0.0</version></metadata></package>",
        true
    )]
    [InlineData(
        "<package><metadata><id>Example</id></metadata></package>",
        true
    )]
    public async Task Publish_InvalidPackage_ReturnsBadRequestAndCleansUp(
        string content,
        bool zip
    )
    {
        using var body = CreateUpload(
            zip ? CreatePackage(content) : Encoding.UTF8.GetBytes(content)
        );

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(StoredFiles);
        Assert.Empty(await _database.PackageVersions.ToListAsync(Ct));
        Assert.Empty(await _database.Packages.ToListAsync(Ct));
    }

    [Fact]
    public async Task Publish_ConcurrentDuplicates_CreatesOnePackageAndReturnsConflictForTheRest()
    {
        byte[][] packages = Enumerable
            .Range(0, 8)
            .Select(index =>
                CreatePackage(
                    Manifest("Example", "1.0.0") + $"<!-- upload {index} -->"
                )
            )
            .ToArray();
        var responses = await Task.WhenAll(
            packages.Select(async package =>
            {
                using var body = CreateUpload(package);
                return await _client.PutAsync("/v3/package", body, Ct);
            })
        );
        try
        {
            int winner = Assert.Single(
                Enumerable.Range(0, responses.Length),
                index => responses[index].StatusCode == HttpStatusCode.Created
            );
            Assert.Equal(
                7,
                responses.Count(response =>
                    response.StatusCode == HttpStatusCode.Conflict
                )
            );
            Assert.Equal(
                packages[winner],
                await File.ReadAllBytesAsync(
                    Path.Combine(
                        _directory.FullName,
                        "packages/example/1.0.0/package.nupkg"
                    ),
                    Ct
                )
            );
            Assert.Single(StoredFiles);
            Assert.Single(await _database.Packages.ToListAsync(Ct));
            Assert.Single(await _database.PackageVersions.ToListAsync(Ct));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Theory]
    [InlineData("text/plain", "anything", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("multipart/form-data", "anything", HttpStatusCode.BadRequest)]
    [InlineData(
        "multipart/form-data; boundary=test",
        "--test--\r\n",
        HttpStatusCode.BadRequest
    )]
    [InlineData(
        "multipart/form-data; boundary=test",
        "garbage",
        HttpStatusCode.BadRequest
    )]
    [InlineData(
        "multipart/form-data; boundary=test",
        "--test\r\nContent-Disposition: form-data; name=package\r\n\r\ntruncated",
        HttpStatusCode.BadRequest
    )]
    public async Task Publish_InvalidRequest_ReturnsClientErrorAndCleansUp(
        string contentType,
        string content,
        HttpStatusCode expected
    )
    {
        using var body = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        body.Headers.TryAddWithoutValidation("Content-Type", contentType);

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task Upload_StorageFailure_PropagatesOriginalExceptionAndCleansUp()
    {
        var failure = new IOException("Simulated disk failure.");
        var service = CreateService(
            new RenameFailureStorage(_storage, failure)
        );
        using var package = new MemoryStream(CreatePackage());

        var actual = await Assert.ThrowsAsync<IOException>(() =>
            service.UploadPackageAsync(package, Ct)
        );

        Assert.Same(failure, actual);
        Assert.Empty(StoredFiles);
        Assert.Empty(await _database.Packages.ToListAsync(Ct));
        Assert.Empty(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Upload_CancellationDuringRename_PropagatesCancellationAndCleansUp()
    {
        using var cancellation =
            CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancellation.Cancel();
        var failure = new OperationCanceledException(cancellation.Token);
        var service = CreateService(
            new RenameFailureStorage(_storage, failure)
        );
        using var package = new MemoryStream(CreatePackage());

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.UploadPackageAsync(package, Ct)
        );

        Assert.Same(failure, actual);
        Assert.Empty(StoredFiles);
        Assert.Empty(await _database.Packages.ToListAsync(Ct));
        Assert.Empty(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Upload_CleanupFailure_PreservesTheInvalidPackageResult()
    {
        var service = CreateService(
            new RenameFailureStorage(
                _storage,
                new IOException("Unused rename failure."),
                failCleanup: true
            )
        );
        using var package = new MemoryStream(CreatePackage("<package>"));

        var result = await service.UploadPackageAsync(package, Ct);

        var error = result switch
        {
            Success<PackageIdentity> => throw new InvalidOperationException(
                "Expected invalid package."
            ),
            Failure<PublishError> failure => failure.Error,
        };
        Assert.True(error is InvalidPackage);
    }

    [Fact]
    public async Task Upload_DatabaseCommitFailure_RemovesPublishedFileAndRollsBackMetadata()
    {
        var failure = new IOException("Simulated database commit failure.");
        await using var database = CreateDatabase(
            new CommitFailureInterceptor(failure)
        );
        var service = CreateService(_storage, database);
        using var package = new MemoryStream(CreatePackage());

        var actual = await Assert.ThrowsAsync<IOException>(() =>
            service.UploadPackageAsync(package, Ct)
        );

        Assert.Same(failure, actual);
        Assert.Empty(StoredFiles);
        Assert.Empty(await _database.Packages.ToListAsync(Ct));
        Assert.Empty(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Publish_DuplicateWithMissingFile_UsesDatabaseIdentityAndReturnsConflict()
    {
        using var firstBody = CreateUpload(CreatePackage());
        using var firstResponse = await _client.PutAsync(
            "/v3/package",
            firstBody,
            Ct
        );
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        await _storage.DeleteObjectAsync(
            "packages/example/1.0.0/package.nupkg",
            Ct
        );

        using var secondBody = CreateUpload(CreatePackage());
        using var secondResponse = await _client.PutAsync(
            "/v3/package",
            secondBody,
            Ct
        );

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Empty(StoredFiles);
        Assert.Single(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Publish_ExistingFileWithoutMetadata_PreservesFileAndRollsBackMetadata()
    {
        byte[] original = [1, 2, 3];
        using var source = new MemoryStream(original);
        await _storage.StoreObjectAsync(
            "packages/example/1.0.0/package.nupkg",
            source,
            Ct
        );
        using var body = CreateUpload(CreatePackage());

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            original,
            await File.ReadAllBytesAsync(StoredFiles.Single().FullName, Ct)
        );
        Assert.Empty(await _database.Packages.ToListAsync(Ct));
        Assert.Empty(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Publish_ConcurrentDifferentVersions_PersistsOnePackageAndIndependentMetadata()
    {
        string[] versions = ["1.0.0", "2.0-BETA+build.42"];
        byte[][] packages = versions
            .Select(
                (version, index) =>
                    CreatePackage(
                        $"""
                        <package><metadata>
                          <id>Example</id><version>{version}</version>
                          <authors>Author {index}</authors><description>Description {index}</description>
                          <title>Title {index}</title><tags>tag{index}</tags>
                          <projectUrl>https://example.com/{index}</projectUrl>
                        </metadata></package>
                        """
                    )
            )
            .ToArray();
        var responses = await Task.WhenAll(
            packages.Select(async package =>
            {
                using var body = CreateUpload(package);
                return await _client.PutAsync("/v3/package", body, Ct);
            })
        );
        try
        {
            Assert.All(responses, response =>
                Assert.Equal(HttpStatusCode.Created, response.StatusCode)
            );
            var storedPackage = await _database
                .Packages.Include(package => package.Versions)
                .SingleAsync(Ct);
            Assert.Equal(2, storedPackage.Versions.Count);
            for (int index = 0; index < versions.Length; index++)
            {
                var version = Assert.Single(storedPackage.Versions, version =>
                    version.Version == versions[index]
                );
                Assert.Equal($"Author {index}", version.Authors);
                Assert.Equal($"Description {index}", version.Description);
                Assert.Equal($"Title {index}", version.Title);
                Assert.Equal($"tag{index}", version.Tags);
                Assert.Equal(
                    $"https://example.com/{index}",
                    version.ProjectUrl
                );
                Assert.Equal(index == 1, version.IsPrerelease);
                Assert.Equal(
                    index == 0 ? "1.0.0" : "2.0.0-beta",
                    version.NormalizedVersion
                );
                Assert.Equal(
                    packages[index].LongLength,
                    version.PackageSizeBytes
                );
                Assert.True(version.IsListed);
            }
            Assert.Equal(2, StoredFiles.Length);
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Theory]
    [InlineData("../escape", "1.0.0")]
    [InlineData("Example/child", "1.0.0")]
    [InlineData("Example\\child", "1.0.0")]
    [InlineData(".Example", "1.0.0")]
    [InlineData("Example..Child", "1.0.0")]
    [InlineData("Example", "../escape")]
    [InlineData("Example", "[1.0.0,2.0.0)")]
    [InlineData("Example", "not-a-version")]
    public async Task Publish_InvalidIdentity_ReturnsBadRequestAndCleansUp(
        string id,
        string version
    )
    {
        using var body = CreateUpload(CreatePackage(Manifest(id, version)));

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Theory]
    [InlineData("1.0", "1.0.0+build.42", "1.0.0")]
    [InlineData("1.0.0.0", "1.0.0", "1.0.0")]
    [InlineData("1.0.0-BETA", "1.0.0-beta+build", "1.0.0-beta")]
    public async Task Publish_EquivalentIdentities_UseOneCanonicalPath(
        string firstVersion,
        string secondVersion,
        string normalizedVersion
    )
    {
        byte[] original = CreatePackage(Manifest("Example", firstVersion));
        using var firstBody = CreateUpload(original);
        using var secondBody = CreateUpload(
            CreatePackage(Manifest("EXAMPLE", secondVersion))
        );

        using var firstResponse = await _client.PutAsync(
            "/v3/package",
            firstBody,
            Ct
        );
        using var secondResponse = await _client.PutAsync(
            "/v3/package",
            secondBody,
            Ct
        );

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Single(StoredFiles);
        Assert.Equal(
            original,
            await File.ReadAllBytesAsync(
                Path.Combine(
                    _directory.FullName,
                    $"packages/example/{normalizedVersion}/package.nupkg"
                ),
                Ct
            )
        );
        var version = await _database.PackageVersions.SingleAsync(Ct);
        Assert.Equal(firstVersion, version.Version);
        Assert.Equal(normalizedVersion, version.NormalizedVersion);
    }

    [Fact]
    public async Task Publish_DifferentIdentitiesWithSameOldFileName_StoreSeparatePackages()
    {
        using var firstBody = CreateUpload(
            CreatePackage(Manifest("A-1.0.0", "2.0.0"))
        );
        using var secondBody = CreateUpload(
            CreatePackage(Manifest("A", "1.0.0-2.0.0"))
        );

        using var firstResponse = await _client.PutAsync(
            "/v3/package",
            firstBody,
            Ct
        );
        using var secondResponse = await _client.PutAsync(
            "/v3/package",
            secondBody,
            Ct
        );

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);
        Assert.Equal(2, StoredFiles.Length);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Publish_PackageSizeLimit_IsEnforcedWithAndWithoutContentLength(
        bool unknownLength,
        bool oversized
    )
    {
        byte[] package = CreatePackage();
        using var factory = WithLimits(options =>
            options.MaxPackageBytes = package.Length - (oversized ? 1 : 0)
        );
        using var client = CreateHttpsClient(factory);
        using var body = new MultipartFormDataContent();
        body.Add(
            unknownLength
                ? new UnknownLengthContent(package)
                : new ByteArrayContent(package),
            "package"
        );

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(
            oversized
                ? HttpStatusCode.RequestEntityTooLarge
                : HttpStatusCode.Created,
            response.StatusCode
        );
        if (oversized)
            Assert.Empty(StoredFiles);
        else
            Assert.Single(StoredFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_TotalRequestSizeLimit_RejectsOversizedBodies(
        bool unknownLength
    )
    {
        using var factory = WithLimits(options => options.MaxPackageBytes = 1);
        using var client = CreateHttpsClient(factory);
        byte[] content = new byte[PackageOptions.MultipartOverheadBytes + 2];
        using HttpContent body = unknownLength
            ? new UnknownLengthContent(content)
            : new ByteArrayContent(content);
        body.Headers.TryAddWithoutValidation(
            "Content-Type",
            "multipart/form-data; boundary=test"
        );

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_ManifestLimit_UsesDecompressedSize(bool oversized)
    {
        string manifest =
            Manifest("Example", "1.0.0")
            + "<!--"
            + new string('x', 4096)
            + "-->";
        int manifestBytes = Encoding.UTF8.GetByteCount(manifest);
        using var factory = WithLimits(options =>
            options.MaxManifestBytes = manifestBytes - (oversized ? 1 : 0)
        );
        using var client = CreateHttpsClient(factory);
        using var body = CreateUpload(CreatePackage(manifest));

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(
            oversized ? HttpStatusCode.BadRequest : HttpStatusCode.Created,
            response.StatusCode
        );
        if (oversized)
            Assert.Empty(StoredFiles);
        else
            Assert.Single(StoredFiles);
    }

    [Theory]
    [InlineData(
        "<package><metadata><id>Example</id><id>Other</id><version>1.0.0</version></metadata></package>"
    )]
    [InlineData(
        "<!DOCTYPE package [<!ENTITY id 'Example'>]><package><metadata><id>&id;</id><version>1.0.0</version></metadata></package>"
    )]
    public async Task Publish_AmbiguousOrDtdManifest_ReturnsBadRequest(
        string manifest
    )
    {
        using var body = CreateUpload(CreatePackage(manifest));

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task Publish_BoundaryExceedsConfiguredLimit_ReturnsBadRequest()
    {
        using var factory = WithLimits(options =>
            options.MaxBoundaryLength = 4
        );
        using var client = CreateHttpsClient(factory);
        using var body = new MultipartFormDataContent("boundary");
        body.Add(new ByteArrayContent(CreatePackage()), "package");

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_ConfiguredStorageRoot_IsUsed(bool relative)
    {
        using var factory =
            new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Dpax", _connectionString);
                builder.UseSetting("Publishing:ApiKey", ApiKey);
                builder.ConfigureServices(services =>
                    services
                        .AddOptions<StorageOptions>()
                        .Configure<IHostEnvironment>(
                            (options, environment) =>
                                options.RootPath = relative
                                    ? Path.GetRelativePath(
                                        environment.ContentRootPath,
                                        _directory.FullName
                                    )
                                    : _directory.FullName
                        )
                );
            });
        using var client = CreateHttpsClient(factory);
        using var body = CreateUpload(CreatePackage());

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(StoredFiles);
    }

    private WebApplicationFactory<Program> WithLimits(
        Action<PackageOptions> configure
    ) =>
        _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.PostConfigure(configure)
            )
        );

    private static HttpClient CreateHttpsClient(
        WebApplicationFactory<Program> factory
    )
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
            }
        );
        client.DefaultRequestHeaders.Add(ApiKeyHeader, ApiKey);
        return client;
    }

    private async Task AssertSearchHitsAsync(string path, int expected)
    {
        using var response = JsonDocument.Parse(
            await _client.GetStringAsync(path, Ct)
        );
        Assert.Equal(
            expected,
            response.RootElement.GetProperty("totalHits").GetInt32()
        );
    }

    private static string Manifest(string id, string version) =>
        $"<package><metadata><id>{id}</id><version>{version}</version></metadata></package>";

    private PackageService CreateService(
        IStorageService storage,
        DpaxDbContext? database = null
    ) =>
        new(
            NullLogger<PackageService>.Instance,
            storage,
            Options.Create(new PackageOptions()),
            database ?? _database
        );

    private DpaxDbContext CreateDatabase(params IInterceptor[] interceptors) =>
        new(
            new DbContextOptionsBuilder<DpaxDbContext>()
                .UseSqlite(_connectionString)
                .AddInterceptors(interceptors)
                .Options
        );

    private static MultipartFormDataContent CreateUpload(byte[] package)
    {
        var body = new MultipartFormDataContent();
        // NuGet ignores the part name and file name; the first section is the package.
        body.Add(
            new ByteArrayContent(package),
            "arbitrary-name",
            "arbitrary-file.nupkg"
        );
        return body;
    }

    private static byte[] CreatePackage(string? manifest = null)
    {
        using var package = new MemoryStream();
        using (
            var archive = new ZipArchive(
                package,
                ZipArchiveMode.Create,
                leaveOpen: true
            )
        )
        {
            using var writer = new StreamWriter(
                archive.CreateEntry("Example.nuspec").Open()
            );
            writer.Write(
                manifest
                    ?? """
                    <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
                      <metadata>
                        <id>Example</id>
                        <version>1.0.0</version>
                        <authors>Dpax</authors>
                        <description>Test package.</description>
                      </metadata>
                    </package>
                    """
            );
        }
        return package.ToArray();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        _database.Dispose();
        _directory.Delete(recursive: true);
        _databaseDirectory.Delete(recursive: true);
    }

    private sealed class RenameFailureStorage(
        IStorageService storage,
        Exception failure,
        bool failCleanup = false
    ) : IStorageService
    {
        public Task StoreObjectAsync(
            string path,
            Stream stream,
            CancellationToken cancellationToken = default
        ) => storage.StoreObjectAsync(path, stream, cancellationToken);

        public Task<Stream?> GetObjectAsync(
            string path,
            CancellationToken cancellationToken = default
        ) => storage.GetObjectAsync(path, cancellationToken);

        public Task RenameObjectAsync(
            string sourcePath,
            string destinationPath,
            CancellationToken cancellationToken = default
        ) => Task.FromException(failure);

        public Task DeleteObjectAsync(
            string path,
            CancellationToken cancellationToken = default
        ) =>
            failCleanup
                ? Task.FromException(
                    new IOException("Simulated cleanup failure.")
                )
                : storage.DeleteObjectAsync(path, cancellationToken);
    }

    private sealed class CommitFailureInterceptor(Exception failure)
        : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) => throw failure;
    }

    private sealed class UnknownLengthContent(byte[] content) : HttpContent
    {
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context
        ) => stream.WriteAsync(content).AsTask();
    }
}
