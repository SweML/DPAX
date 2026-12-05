using System.Data.Common;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Results;
using Dpax.Services;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dpax.Tests;

public sealed class PublishPackageTests : IDisposable
{
    private const string ApiKey = "test-publishing-key";
    private const string ApiKeyHeader = "X-NuGet-ApiKey";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory(
        "Dpax.Publish.Tests."
    );
    private readonly DirectoryInfo _databaseDirectory = Directory.CreateTempSubdirectory(
        "Dpax.Publish.Database.Tests."
    );
    private readonly string _connectionString;
    private readonly DpaxDbContext _database;
    private readonly FileSystemStorageService _storage;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;
    private CancellationToken Ct => TestContext.Current.CancellationToken;
    private FileInfo[] StoredFiles => _directory.GetFiles("*", SearchOption.AllDirectories);

    public PublishPackageTests()
    {
        _connectionString =
            $"Data Source={Path.Combine(_databaseDirectory.FullName, "dpax.db")};Pooling=False";
        _database = CreateDatabase();
        _storage = new FileSystemStorageService(
            NullLogger<FileSystemStorageService>.Instance,
            _directory.FullName
        );
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Dpax", _connectionString);
            builder.UseSetting("Publishing:ApiKey", ApiKey);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IStorageService>();
                services.AddSingleton<IStorageService>(_storage);
            });
        });
        _client = CreateHttpsClient(_factory);
    }

    [Theory]
    [InlineData("PUT", "/v3/package", null)]
    [InlineData("PUT", "/v3/package", "invalid")]
    [InlineData("PUT", "/v3/symbolpackage", null)]
    [InlineData("PUT", "/v3/symbolpackage", "invalid")]
    [InlineData("DELETE", "/v3/package/example/1.0.0", null)]
    [InlineData("DELETE", "/v3/package/example/1.0.0", "invalid")]
    [InlineData("POST", "/v3/package/example/1.0.0", null)]
    [InlineData("POST", "/v3/package/example/1.0.0", "invalid")]
    public async Task PackageWrite_RequiresValidKey(string method, string path, string? key)
    {
        _client.DefaultRequestHeaders.Remove(ApiKeyHeader);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (key is not null)
            request.Headers.Add(ApiKeyHeader, key);

        using var response = await _client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task PackageDownload_SupportsRangesAndConditionalReads()
    {
        byte[] archive = CreatePackage();
        using var upload = CreateUpload(archive);
        using var published = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        const string path = "/v3/flatcontainer/example/1.0.0/example.1.0.0.nupkg";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Range = new RangeHeaderValue(10, 19);
        using var partial = await _client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(
            new ContentRangeHeaderValue(10, 19, archive.Length),
            partial.Content.Headers.ContentRange
        );
        Assert.Equal(archive[10..20], await partial.Content.ReadAsByteArrayAsync(Ct));

        using var outOfBounds = new HttpRequestMessage(HttpMethod.Get, path);
        outOfBounds.Headers.Range = new RangeHeaderValue(archive.Length, null);
        using var invalid = await _client.SendAsync(outOfBounds, Ct);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, invalid.StatusCode);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, path);
        Assert.NotNull(partial.Content.Headers.LastModified);
        string sha512 = Convert.ToBase64String(SHA512.HashData(archive));
        Assert.Equal(
            sha512,
            await _database.PackageVersions.Select(version => version.PackageSha512).SingleAsync(Ct)
        );
        Assert.Equal($"\"{sha512}\"", partial.Headers.ETag?.Tag);
        conditional.Headers.IfNoneMatch.Add(partial.Headers.ETag!);
        using var cached = await _client.SendAsync(conditional, Ct);
        Assert.Equal(HttpStatusCode.NotModified, cached.StatusCode);
        Assert.Empty(await cached.Content.ReadAsByteArrayAsync(Ct));

        Assert.Equal(archive, await _client.GetByteArrayAsync(path, Ct));
        Assert.Equal(
            1,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
        );
    }

    [Fact]
    public async Task Discovery_ReportsConfiguredAdvisoriesOnlyForAffectedVersions()
    {
        string path = Path.Combine(_databaseDirectory.FullName, "advisories.json");
        await File.WriteAllTextAsync(
            path,
            """
            {
              "Example": [
                { "url": "https://example.test/advisory", "severity": 2, "versions": "[1.0.0, 2.0.0)" }
              ]
            }
            """,
            Ct
        );
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VulnerabilityInfo:AdvisoryFile", path)
        );
        using var client = CreateHttpsClient(factory);

        using var first = CreateUpload(CreatePackage(Manifest("Example", "1.0.0")));
        using var firstResponse = await client.PutAsync("/v3/package", first, Ct);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        using var search = JsonDocument.Parse(
            await client.GetStringAsync("/v3/search?q=example", Ct)
        );
        var result = Assert.Single(search.RootElement.GetProperty("data").EnumerateArray());
        var advisory = Assert.Single(result.GetProperty("vulnerabilities").EnumerateArray());
        Assert.Equal(2, advisory.GetProperty("severity").GetInt32());

        using var next = CreateUpload(CreatePackage(Manifest("Example", "2.0.0")));
        using var nextResponse = await client.PutAsync("/v3/package", next, Ct);
        Assert.Equal(HttpStatusCode.Created, nextResponse.StatusCode);
        var current = await client.GetFromJsonAsync<SearchResponseDto>("/v3/search?q=example", Ct);
        Assert.NotNull(current);
        Assert.Empty(Assert.Single(current.Data).Vulnerabilities);

        using var old = JsonDocument.Parse(
            await client.GetStringAsync("/v3/registration/example/1.0.0.json", Ct)
        );
        var metadata = old.RootElement.GetProperty("catalogEntry");
        var registrationAdvisory = Assert.Single(
            metadata.GetProperty("vulnerabilities").EnumerateArray()
        );
        Assert.Equal("2", registrationAdvisory.GetProperty("severity").GetString());
        Assert.Equal(
            "https://example.test/advisory",
            registrationAdvisory.GetProperty("advisoryUrl").GetString()
        );
    }

    [Fact]
    public async Task Registration_AdvertisesBoundedPagesForLongVersionHistories()
    {
        var package = new Package
        {
            DisplayId = "LongHistory",
            NormalizedId = "longhistory",
            Versions = Enumerable
                .Range(0, 129)
                .Reverse()
                .Select(index => new PackageVersion
                {
                    Version = $"1.0.{index}",
                    NormalizedVersion = $"1.0.{index}",
                    Authors = "Dpax",
                    Description = string.Empty,
                    RequiresSemVer2 = false,
                    IsListed = index != 64,
                })
                .ToArray(),
        };
        _database.Packages.Add(package);
        await _database.SaveChangesAsync(Ct);

        const string path = "/v3/registration/longhistory/index.json";
        var index = await _client.GetFromJsonAsync<RegistrationIndexDto>(path, Ct);
        Assert.NotNull(index);
        Assert.Equal(3, index.Count);
        Assert.Equal([64, 64, 1], index.Items.Select(page => page.Count));
        Assert.All(index.Items, page => Assert.Null(page.Items));
        Assert.Equal("1.0.63", index.Items[0].Upper);
        Assert.Equal("1.0.64", index.Items[1].Lower);

        var page = await _client.GetFromJsonAsync<RegistrationPageDto>(index.Items[1].Url, Ct);
        Assert.NotNull(page);
        Assert.Equal("https://localhost" + path, page.Parent);
        Assert.NotNull(page.Items);
        Assert.Equal(64, page.Items.Count);
        Assert.Equal("1.0.64", page.Items[0].CatalogEntry.Version);
        Assert.False(page.Items[0].Listed);
        Assert.Equal("1.0.127", page.Items[^1].CatalogEntry.Version);
    }

    [Fact]
    public async Task PackageAssets_AreLinkedFromSearchAndRegistrationAndServedSafely()
    {
        const string embedded = """
            <package><metadata><id>Embedded</id><version>1.0.0</version>
              <icon>images/icon.png</icon>
              <license type="file">LICENSE.txt</license>
            </metadata></package>
            """;
        const string expression = """
            <package><metadata><id>Expression</id><version>1.0.0</version>
              <license type="expression">MIT OR Apache-2.0</license>
            </metadata></package>
            """;
        byte[] icon = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jC1sAAAAASUVORK5CYII="
        );
        byte[] license = Encoding.UTF8.GetBytes("Test license.");
        using var embeddedUpload = CreateUpload(
            CreatePackageWithFiles(embedded, ("images/icon.png", icon), ("LICENSE.txt", license))
        );
        using var embeddedPublish = await _client.PutAsync("/v3/package", embeddedUpload, Ct);
        Assert.Equal(HttpStatusCode.Created, embeddedPublish.StatusCode);

        using var expressionUpload = CreateUpload(CreatePackage(expression));
        using var expressionPublish = await _client.PutAsync("/v3/package", expressionUpload, Ct);
        Assert.Equal(HttpStatusCode.Created, expressionPublish.StatusCode);

        var search = await _client.GetFromJsonAsync<SearchResponseDto>("/v3/search", Ct);
        Assert.NotNull(search);
        var embeddedResult = Assert.Single(search.Data, result => result.Id == "Embedded");
        const string packageContent = "https://localhost/v3/flatcontainer/embedded/1.0.0/";
        Assert.Equal(packageContent + "icon", embeddedResult.IconUrl);
        Assert.Equal(packageContent + "license", embeddedResult.LicenseUrl);
        using var iconResponse = await _client.GetAsync(embeddedResult.IconUrl, Ct);
        Assert.Equal("image/png", iconResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(icon, await iconResponse.Content.ReadAsByteArrayAsync(Ct));
        using var licenseResponse = await _client.GetAsync(embeddedResult.LicenseUrl, Ct);
        Assert.Equal("text/plain", licenseResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            "nosniff",
            Assert.Single(licenseResponse.Headers.GetValues("X-Content-Type-Options"))
        );
        Assert.Equal(license, await licenseResponse.Content.ReadAsByteArrayAsync(Ct));

        var expressionResult = Assert.Single(search.Data, result => result.Id == "Expression");
        Assert.Equal(
            "https://licenses.nuget.org/MIT%20OR%20Apache-2.0",
            expressionResult.LicenseUrl
        );
        var leaf = await _client.GetFromJsonAsync<RegistrationLeafDto>(
            expressionResult.Versions[0].Id,
            Ct
        );
        Assert.NotNull(leaf);
        Assert.Equal(expressionResult.LicenseUrl, leaf.CatalogEntry.LicenseUrl);
        Assert.Equal("MIT OR Apache-2.0", leaf.CatalogEntry.LicenseExpression);

        using var noEmbeddedLicense = await _client.GetAsync(
            "/v3/flatcontainer/expression/1.0.0/license",
            Ct
        );
        Assert.Equal(HttpStatusCode.NotFound, noEmbeddedLicense.StatusCode);
    }

    [Fact]
    public async Task NuGetJsonResources_HeadReturnsStatusAndHeadersWithoutBody()
    {
        using var upload = CreateUpload(CreatePackage());
        using var published = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        foreach (
            string path in new[]
            {
                "/v3/index.json",
                "/v3/search",
                "/v3/autocomplete?id=example",
                "/v3/flatcontainer/example/index.json",
                "/v3/registration/example/index.json",
                "/v3/registration/example/1.0.0.json",
            }
        )
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, path);
            using var response = await _client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(Ct));
        }

        using var missing = new HttpRequestMessage(
            HttpMethod.Head,
            "/v3/registration/missing/index.json"
        );
        using var notFound = await _client.SendAsync(missing, Ct);
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task Discovery_IndexesAndBackfillsSemVer2DependencyRanges()
    {
        const string manifest = """
            <package><metadata><id>SemVerDependency</id><version>1.0.0</version>
              <dependencies><dependency id="Some.Library" version="[2.0.0, 3.0.0-beta.1)" /></dependencies>
            </metadata></package>
            """;
        using var upload = CreateUpload(CreatePackage(manifest));
        using var published = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        const string search = "/v3/search?q=semverdependency";
        const string autocomplete = "/v3/autocomplete?q=semverdependency";
        const string optIn = "&semVerLevel=2.0.0";
        await AssertSearchHitsAsync(search, 0);
        await AssertSearchHitsAsync(search + optIn, 1);
        await AssertSearchHitsAsync(autocomplete, 0);
        await AssertSearchHitsAsync(autocomplete + optIn, 1);

        await _database.Database.ExecuteSqlAsync(
            $"UPDATE PackageVersions SET RequiresSemVer2 = NULL",
            Ct
        );
        using var restarted = _factory.WithWebHostBuilder(_ => { });
        using var client = CreateHttpsClient(restarted);
        var afterRestart = await client.GetFromJsonAsync<SearchResponseDto>(search, Ct);
        Assert.NotNull(afterRestart);
        Assert.Equal(0, afterRestart.TotalHits);
        Assert.True(
            await _database
                .PackageVersions.Select(version => version.RequiresSemVer2)
                .SingleAsync(Ct)
        );
    }

    [Fact]
    public async Task Catalog_PreservesPublishAndListingHistoryWithPackageHashes()
    {
        var index = await _client.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", Ct);
        Assert.NotNull(index);
        var resource = Assert.Single(index.Resources, resource => resource.Type == "Catalog/3.0.0");
        var empty = await _client.GetFromJsonAsync<CatalogIndexDto>(resource.Id, Ct);
        Assert.NotNull(empty);
        Assert.Empty(empty.Items);

        byte[] archive = CreatePackage();
        using var upload = CreateUpload(archive);
        using var publish = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, publish.StatusCode);

        const string listingPath = "/v3/package/example/1.0.0";
        using var unlist = await _client.DeleteAsync(listingPath, Ct);
        using var repeat = await _client.DeleteAsync(listingPath, Ct);
        using var relist = await _client.PostAsync(listingPath, null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlist.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeat.StatusCode);
        Assert.Equal(HttpStatusCode.OK, relist.StatusCode);

        var history = await _client.GetFromJsonAsync<CatalogIndexDto>(resource.Id, Ct);
        Assert.NotNull(history);
        var summary = Assert.Single(history.Items);
        Assert.Equal(3, summary.Count);
        var page = await _client.GetFromJsonAsync<CatalogPageDto>(summary.Url, Ct);
        Assert.NotNull(page);
        Assert.Equal(resource.Id, page.Parent);
        Assert.Equal(history.CommitId, page.Items[^1].CommitId);
        Assert.Equal(3, page.Items.Select(item => item.CommitTimeStamp).Distinct().Count());
        Assert.Equal(page.Items.OrderBy(item => item.CommitTimeStamp), page.Items);

        var listed = new List<bool>();
        foreach (var item in page.Items)
        {
            Assert.Equal("nuget:PackageDetails", item.Type);
            var leaf = await _client.GetFromJsonAsync<CatalogPackageDetailsDto>(item.Url, Ct);
            Assert.NotNull(leaf);
            Assert.Equal("Example", leaf.Id);
            Assert.Equal("1.0.0", leaf.Version);
            Assert.Equal(item.CommitId, leaf.CommitId);
            Assert.Equal("SHA512", leaf.PackageHashAlgorithm);
            Assert.Equal(Convert.ToBase64String(SHA512.HashData(archive)), leaf.PackageHash);
            Assert.Equal(archive.LongLength, leaf.PackageSize);
            listed.Add(leaf.Listed);
        }

        Assert.Equal([true, false, true], listed);
        Assert.Equal(
            0,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
        );
    }

    [Fact]
    public async Task SymbolPublish_RequiresMatchingPackageAndReplacesArchive()
    {
        const string publishPath = "/v3/symbolpackage";
        const string download = "/v3/flatcontainer/example/1.0.0/example.1.0.0.snupkg";
        byte[] symbols = CreatePackage(Manifest("Example", "1.0.0"), ("lib/Example.pdb", "BSJB"));
        using var missing = await _client.PutAsync(publishPath, CreateUpload(symbols), Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        using var published = await _client.PutAsync(
            "/v3/package",
            CreateUpload(CreatePackage()),
            Ct
        );
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        using var missingSymbols = await _client.GetAsync(download, Ct);
        Assert.Equal(HttpStatusCode.NotFound, missingSymbols.StatusCode);

        using var invalid = await _client.PutAsync(publishPath, CreateUpload(CreatePackage()), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var windowsPdb = await _client.PutAsync(
            publishPath,
            CreateUpload(
                CreatePackage(Manifest("Example", "1.0.0"), ("lib/Example.pdb", "Microsoft C/C++"))
            ),
            Ct
        );
        Assert.Equal(HttpStatusCode.BadRequest, windowsPdb.StatusCode);

        using var initial = await _client.PutAsync(publishPath, CreateUpload(symbols), Ct);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        Assert.Equal(symbols, await _client.GetByteArrayAsync(download, Ct));

        byte[] replacement = CreatePackage(
            Manifest("Example", "1.0.0"),
            ("lib/Example.pdb", "BSJB second")
        );
        using var replaced = await _client.PutAsync(publishPath, CreateUpload(replacement), Ct);
        Assert.Equal(HttpStatusCode.Created, replaced.StatusCode);
        Assert.Equal(replacement, await _client.GetByteArrayAsync(download, Ct));
        Assert.Equal(
            0,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
        );
        Assert.Equal(2, StoredFiles.Length);
    }

    [Fact]
    public async Task Readme_UsesAdvertisedTemplateAndServesUnlistedPackages()
    {
        const string manifest = """
            <package><metadata>
              <id>Example</id><version>1.0.0+build</version><readme>docs/Getting Started.md</readme>
            </metadata></package>
            """;
        const string markdown = "# Example\n\n<script>ignored</script>";
        using var upload = CreateUpload(
            CreatePackage(manifest, ("docs/Getting%20Started.md", markdown))
        );
        using var published = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        using var unlisted = await _client.DeleteAsync("/v3/package/example/1.0.0", Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlisted.StatusCode);

        var index = await _client.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", Ct);
        Assert.NotNull(index);
        var template = Assert.Single(index.Resources, resource =>
            resource.Type == "ReadmeUriTemplate/6.13.0"
        );
        var url = template.Id.Replace("{lower_id}", "example").Replace("{lower_version}", "1.0.0");
        using var readme = await _client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, readme.StatusCode);
        Assert.Equal("text/plain", readme.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(readme.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(markdown, await readme.Content.ReadAsStringAsync(Ct));
        Assert.Equal(
            0,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing.md")]
    [InlineData("../readme.md")]
    public async Task Readme_WithoutAValidEmbeddedFile_ReturnsNotFound(string readme)
    {
        string manifest =
            $"<package><metadata><id>Example</id><version>1.0.0</version><readme>{readme}</readme></metadata></package>";
        using var upload = CreateUpload(CreatePackage(manifest, ("../readme.md", "ignored")));
        using var published = await _client.PutAsync("/v3/package", upload, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        using var response = await _client.GetAsync("/v3/flatcontainer/example/1.0.0/readme", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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
        using var registration = await _client.SendAsync(registrationRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
        Assert.Equal("gzip", Assert.Single(registration.Content.Headers.ContentEncoding));
        using var gzip = new GZipStream(
            await registration.Content.ReadAsStreamAsync(Ct),
            CompressionMode.Decompress
        );
        using var index = await JsonDocument.ParseAsync(gzip, cancellationToken: Ct);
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
    public async Task Registration_AdvertisesLegacyHivesWithCorrectCompressionAndVersions()
    {
        string[] manifests =
        [
            Manifest("Example", "1.0.0"),
            Manifest("Example", "2.0.0-beta.1+build"),
            """
                <package><metadata><id>Example</id><version>3.0.0</version>
                  <dependencies><dependency id="Some.Library" version="[2.0.0-beta.1, 3.0.0)" /></dependencies>
                </metadata></package>
                """,
        ];
        foreach (string manifest in manifests)
        {
            using var body = CreateUpload(CreatePackage(manifest));
            using var published = await _client.PutAsync("/v3/package", body, Ct);
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        var index = await _client.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", Ct);
        Assert.NotNull(index);
        var legacy = Assert.Single(index.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl"
        );
        var compressed = Assert.Single(index.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl/3.4.0"
        );
        var modern = Assert.Single(index.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl/3.6.0"
        );
        Assert.Contains(index.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl/3.0.0-beta" && resource.Id == legacy.Id
        );
        Assert.Contains(index.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl/3.0.0-rc" && resource.Id == legacy.Id
        );

        foreach (var resource in new[] { legacy, compressed, modern })
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                resource.Id + "example/index.json"
            );
            request.Headers.AcceptEncoding.ParseAdd("gzip");
            using var response = await _client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var body = await response.Content.ReadAsStreamAsync(Ct);
            using var gzip =
                resource == legacy ? null : new GZipStream(body, CompressionMode.Decompress);
            Assert.Equal(gzip is null ? [] : ["gzip"], response.Content.Headers.ContentEncoding);
            var registration = await JsonSerializer.DeserializeAsync<RegistrationIndexDto>(
                gzip ?? body,
                JsonSerializerOptions.Web,
                Ct
            );
            Assert.NotNull(registration);
            var page = Assert.Single(registration.Items);
            Assert.Equal("1.0.0", page.Lower);
            Assert.Equal(resource == modern ? "3.0.0" : "1.0.0", page.Upper);
            Assert.NotNull(page.Items);
            Assert.Equal(resource == modern ? 3 : 1, page.Items.Count);
            Assert.Equal(resource.Id + "example/1.0.0.json", page.Items[0].Url);

            using var hidden = await _client.GetAsync(resource.Id + "example/3.0.0.json", Ct);
            Assert.Equal(
                resource == modern ? HttpStatusCode.OK : HttpStatusCode.NotFound,
                hidden.StatusCode
            );
        }
    }

    [Fact]
    public async Task PublishedPackage_CanBeDiscoveredAndDownloadedAfterUnlisting()
    {
        byte[] package = CreatePackage(Manifest("Example", "1.0.0-beta.1+build"));
        using var body = CreateUpload(package);
        using var published = await _client.PutAsync("/v3/package", body, Ct);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        const string listingPath = "/v3/package/EXAMPLE/1.0.0-beta.1";
        const string searchPath = "/v3/search?q=example&prerelease=true&semVerLevel=2.0.0";
        const string autocompleteOptions = "&prerelease=true&semVerLevel=2.0.0";
        const string autocompleteIds = "/v3/autocomplete?q=example" + autocompleteOptions;
        const string autocompleteVersions = "/v3/autocomplete?id=example" + autocompleteOptions;
        await AssertSearchHitsAsync(searchPath, 1);
        await AssertSearchHitsAsync(autocompleteIds, 1);
        using var unlisted = await _client.DeleteAsync(listingPath, Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlisted.StatusCode);
        using var unlistedAgain = await _client.DeleteAsync(listingPath, Ct);
        Assert.Equal(HttpStatusCode.NoContent, unlistedAgain.StatusCode);
        await AssertSearchHitsAsync(searchPath, 0);
        await AssertSearchHitsAsync(autocompleteIds, 0);
        var hiddenVersions = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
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
        Assert.Equal("1.0.0-beta.1", versions.RootElement.GetProperty("versions")[0].GetString());

        using var registration = JsonDocument.Parse(
            await _client.GetStringAsync("/v3/registration/example/index.json", Ct)
        );
        var item = registration.RootElement.GetProperty("items")[0].GetProperty("items")[0];
        using var leaf = JsonDocument.Parse(
            await _client.GetStringAsync(item.GetProperty("@id").GetString(), Ct)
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

        using var headRequest = new HttpRequestMessage(HttpMethod.Head, download);
        using var head = await _client.SendAsync(headRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(package.LongLength, head.Content.Headers.ContentLength);
        string manifest = await _client.GetStringAsync(versionPath + "/example.nuspec", Ct);
        Assert.Equal(
            "1.0.0-beta.1+build",
            XDocument.Parse(manifest).Root?.Element("metadata")?.Element("version")?.Value
        );
        using var wrongFile = await _client.GetAsync(versionPath + "/wrong.nupkg", Ct);
        Assert.Equal(HttpStatusCode.NotFound, wrongFile.StatusCode);
        Assert.Equal(
            0,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
        );

        var downloads = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    _client.GetByteArrayAsync(
                        leaf.RootElement.GetProperty("packageContent").GetString(),
                        Ct
                    )
                )
        );
        Assert.All(downloads, bytes => Assert.Equal(package, bytes));
        using var relisted = await _client.PostAsync(listingPath, null, Ct);
        Assert.Equal(HttpStatusCode.OK, relisted.StatusCode);
        using var relistedAgain = await _client.PostAsync(listingPath, null, Ct);
        Assert.Equal(HttpStatusCode.OK, relistedAgain.StatusCode);
        await AssertSearchHitsAsync(searchPath, 1);
        await AssertSearchHitsAsync(autocompleteIds, 1);
        var listedVersions = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
            autocompleteVersions,
            Ct
        );
        Assert.NotNull(listedVersions);
        Assert.Equal("1.0.0-beta.1+build", Assert.Single(listedVersions.Data));
        Assert.Equal(
            4,
            await _database.PackageVersions.Select(version => version.DownloadCount).SingleAsync(Ct)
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
    public async Task Search_PackageTypesAreIndexedOnPublishAndBackfilledOnStartup()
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
        await AssertSearchHitsAsync(path, 1);
        await _database.Database.ExecuteSqlAsync(
            $"UPDATE PackageVersions SET PackageTypes = NULL",
            Ct
        );

        using var restarted = _factory.WithWebHostBuilder(_ => { });
        using var client = CreateHttpsClient(restarted);
        var result = await client.GetFromJsonAsync<SearchResponseDto>(path, Ct);
        Assert.NotNull(result);
        Assert.Equal(
            ["DotnetTool", "Custom"],
            Assert.Single(result.Data).PackageTypes.Select(type => type.Name)
        );
    }

    [Fact]
    public async Task Registration_ReturnsDependencyGroupsFromPublishedManifests()
    {
        const string groupedManifest = """
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>Example</id><version>1.0.0</version>
                <dependencies>
                  <group targetFramework="net8.0">
                    <dependency id="Some.Library" version="[2.0.0, 3.0.0)" />
                  </group>
                  <group targetFramework="net9.0" />
                </dependencies>
              </metadata>
            </package>
            """;
        const string ungroupedManifest = """
            <package>
              <metadata>
                <id>Example</id><version>2.0.0</version>
                <dependencies><dependency id="Any.Version" /></dependencies>
              </metadata>
            </package>
            """;
        foreach (var manifest in new[] { groupedManifest, ungroupedManifest })
        {
            using var upload = CreateUpload(CreatePackage(manifest));
            using var published = await _client.PutAsync("/v3/package", upload, Ct);
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        var index = await _client.GetFromJsonAsync<RegistrationIndexDto>(
            "/v3/registration/example/index.json",
            Ct
        );
        Assert.NotNull(index);
        var versions = Assert.Single(index.Items).Items;
        Assert.NotNull(versions);
        var groups = versions[0].CatalogEntry.DependencyGroups;
        Assert.Equal("net8.0", groups[0].TargetFramework);
        Assert.Equal(
            new RegistrationDependencyDto("Some.Library", "[2.0.0, 3.0.0)"),
            Assert.Single(groups[0].Dependencies)
        );
        Assert.Equal("net9.0", groups[1].TargetFramework);
        Assert.Empty(groups[1].Dependencies);

        var ungrouped = Assert.Single(versions[1].CatalogEntry.DependencyGroups);
        Assert.Null(ungrouped.TargetFramework);
        Assert.Equal(
            new RegistrationDependencyDto("Any.Version", null),
            Assert.Single(ungrouped.Dependencies)
        );

        var leaf = await _client.GetFromJsonAsync<RegistrationLeafDto>(versions[0].Url, Ct);
        Assert.NotNull(leaf);
        Assert.Equal(groups[0].Dependencies, leaf.CatalogEntry.DependencyGroups[0].Dependencies);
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
                Path.Combine(_directory.FullName, "packages/example/1.0.0/package.nupkg"),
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
    [InlineData("<package><metadata><version>1.0.0</version></metadata></package>", true)]
    [InlineData("<package><metadata><id>Example</id></metadata></package>", true)]
    public async Task Publish_InvalidPackage_ReturnsBadRequestAndCleansUp(string content, bool zip)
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
                CreatePackage(Manifest("Example", "1.0.0") + $"<!-- upload {index} -->")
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
            int winner = Assert.Single(Enumerable.Range(0, responses.Length), index =>
                responses[index].StatusCode == HttpStatusCode.Created
            );
            Assert.Equal(
                7,
                responses.Count(response => response.StatusCode == HttpStatusCode.Conflict)
            );
            Assert.Equal(
                packages[winner],
                await File.ReadAllBytesAsync(
                    Path.Combine(_directory.FullName, "packages/example/1.0.0/package.nupkg"),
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
    [InlineData("multipart/form-data; boundary=test", "--test--\r\n", HttpStatusCode.BadRequest)]
    [InlineData("multipart/form-data; boundary=test", "garbage", HttpStatusCode.BadRequest)]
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
        var service = CreateService(new RenameFailureStorage(_storage, failure));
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
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancellation.Cancel();
        var failure = new OperationCanceledException(cancellation.Token);
        var service = CreateService(new RenameFailureStorage(_storage, failure));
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
        await using var database = CreateDatabase(new CommitFailureInterceptor(failure));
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
        using var firstResponse = await _client.PutAsync("/v3/package", firstBody, Ct);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        await _storage.DeleteObjectAsync("packages/example/1.0.0/package.nupkg", Ct);

        using var secondBody = CreateUpload(CreatePackage());
        using var secondResponse = await _client.PutAsync("/v3/package", secondBody, Ct);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Empty(StoredFiles);
        Assert.Single(await _database.PackageVersions.ToListAsync(Ct));
    }

    [Fact]
    public async Task Publish_ExistingFileWithoutMetadata_PreservesFileAndRollsBackMetadata()
    {
        byte[] original = [1, 2, 3];
        using var source = new MemoryStream(original);
        await _storage.StoreObjectAsync("packages/example/1.0.0/package.nupkg", source, Ct);
        using var body = CreateUpload(CreatePackage());

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(original, await File.ReadAllBytesAsync(StoredFiles.Single().FullName, Ct));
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
                Assert.Equal($"https://example.com/{index}", version.ProjectUrl);
                Assert.Equal(index == 1, version.IsPrerelease);
                Assert.Equal(index == 0 ? "1.0.0" : "2.0.0-beta", version.NormalizedVersion);
                Assert.Equal(packages[index].LongLength, version.PackageSizeBytes);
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
        using var secondBody = CreateUpload(CreatePackage(Manifest("EXAMPLE", secondVersion)));

        using var firstResponse = await _client.PutAsync("/v3/package", firstBody, Ct);
        using var secondResponse = await _client.PutAsync("/v3/package", secondBody, Ct);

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
        using var firstBody = CreateUpload(CreatePackage(Manifest("A-1.0.0", "2.0.0")));
        using var secondBody = CreateUpload(CreatePackage(Manifest("A", "1.0.0-2.0.0")));

        using var firstResponse = await _client.PutAsync("/v3/package", firstBody, Ct);
        using var secondResponse = await _client.PutAsync("/v3/package", secondBody, Ct);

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
            unknownLength ? new UnknownLengthContent(package) : new ByteArrayContent(package),
            "package"
        );

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(
            oversized ? HttpStatusCode.RequestEntityTooLarge : HttpStatusCode.Created,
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
    public async Task Publish_TotalRequestSizeLimit_RejectsOversizedBodies(bool unknownLength)
    {
        using var factory = WithLimits(options => options.MaxPackageBytes = 1);
        using var client = CreateHttpsClient(factory);
        byte[] content = new byte[PackageOptions.MultipartOverheadBytes + 2];
        using HttpContent body = unknownLength
            ? new UnknownLengthContent(content)
            : new ByteArrayContent(content);
        body.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=test");

        using var response = await client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_ManifestLimit_UsesDecompressedSize(bool oversized)
    {
        string manifest = Manifest("Example", "1.0.0") + "<!--" + new string('x', 4096) + "-->";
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
    public async Task Publish_AmbiguousOrDtdManifest_ReturnsBadRequest(string manifest)
    {
        using var body = CreateUpload(CreatePackage(manifest));

        using var response = await _client.PutAsync("/v3/package", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(StoredFiles);
    }

    [Fact]
    public async Task Publish_BoundaryExceedsConfiguredLimit_ReturnsBadRequest()
    {
        using var factory = WithLimits(options => options.MaxBoundaryLength = 4);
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
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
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

    private WebApplicationFactory<Program> WithLimits(Action<PackageOptions> configure) =>
        _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.PostConfigure(configure))
        );

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(ApiKeyHeader, ApiKey);
        return client;
    }

    private async Task AssertSearchHitsAsync(string path, int expected)
    {
        using var response = JsonDocument.Parse(await _client.GetStringAsync(path, Ct));
        Assert.Equal(expected, response.RootElement.GetProperty("totalHits").GetInt32());
    }

    private static string Manifest(string id, string version) =>
        $"<package><metadata><id>{id}</id><version>{version}</version></metadata></package>";

    private PackageService CreateService(IStorageService storage, DpaxDbContext? database = null) =>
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
        body.Add(new ByteArrayContent(package), "arbitrary-name", "arbitrary-file.nupkg");
        return body;
    }

    private static byte[] CreatePackage(
        string? manifest = null,
        params (string Path, string Content)[] entries
    ) =>
        CreatePackageWithFiles(
            manifest,
            entries.Select(entry => (entry.Path, Encoding.UTF8.GetBytes(entry.Content))).ToArray()
        );

    private static byte[] CreatePackageWithFiles(
        string? manifest,
        params (string Path, byte[] Content)[] entries
    )
    {
        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("Example.nuspec").Open()))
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

            foreach (var entry in entries)
            {
                using var stream = archive.CreateEntry(entry.Path).Open();
                stream.Write(entry.Content);
            }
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

        public Task ReplaceObjectAsync(
            string sourcePath,
            string destinationPath,
            CancellationToken cancellationToken = default
        ) => Task.FromException(failure);

        public Task DeleteObjectAsync(string path, CancellationToken cancellationToken = default) =>
            failCleanup
                ? Task.FromException(new IOException("Simulated cleanup failure."))
                : storage.DeleteObjectAsync(path, cancellationToken);
    }

    private sealed class CommitFailureInterceptor(Exception failure) : DbTransactionInterceptor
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

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(content).AsTask();
    }
}
