using System.Net;
using System.Text.Json;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NuGet.Versioning;

namespace Dpax.Tests;

public sealed class SearchTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory(
        "Dpax.Search.Tests."
    );
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public SearchTests()
    {
        var connectionString =
            $"Data Source={Path.Combine(_directory.FullName, "dpax.db")};Pooling=False";
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Dpax", connectionString)
        );
        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );
    }

    [Theory]
    [InlineData("", 1, "1.0.0")]
    [InlineData("&semVerLevel=1.0.0", 1, "1.0.0")]
    [InlineData("&semVerLevel=2.0.0", 2, "2.0.0+build")]
    public async Task Search_SemVerLevelFiltersPackagesAndLatestVersion(
        string options,
        int hits,
        string latest
    )
    {
        await SeedAsync(
            CreatePackage("Example.Mixed", ("1.0.0", true), ("2.0.0+build", true)),
            CreatePackage("Example.Preview", ("3.0.0-beta.1", true))
        );

        var result = await SearchAsync("?q=example&prerelease=true" + options);
        Assert.Equal(hits, result.TotalHits);
        Assert.Equal(latest, result.Data[0].Version);
        Assert.Equal($"Description {latest}", result.Data[0].Description);
    }

    [Fact]
    public async Task Search_MatchesMetadataFromEligibleVersionsWhileAutocompleteMatchesIds()
    {
        var titled = CreatePackage("First", ("1.0.0", true), ("2.0.0", true));
        titled.Versions.First().Title = "Example Gateway";
        var described = CreatePackage("Second", ("1.0.0", true));
        described.Versions.Single().Description = "This is an Example gateway";
        var tagged = CreatePackage("Third", ("1.0.0", true));
        tagged.Versions.Single().Tags = "logging, EXAMPLE";
        var hidden = CreatePackage("Fourth", ("1.0.0", false), ("2.0.0", true));
        hidden.Versions.First().Title = "Example";
        var preview = CreatePackage("Fifth", ("1.0.0-beta", true));
        preview.Versions.Single().Title = "Example";
        await SeedAsync(titled, described, tagged, hidden, preview);

        var results = await SearchAsync("?q=eXample&skip=1&take=1");
        Assert.Equal(3, results.TotalHits);
        Assert.Equal("Second", Assert.Single(results.Data).Id);
        Assert.Equal(4, (await SearchAsync("?q=example&prerelease=true")).TotalHits);

        var autocomplete = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
            "/v3/autocomplete?q=example",
            Ct
        );
        Assert.NotNull(autocomplete);
        Assert.Empty(autocomplete.Data);
    }

    [Fact]
    public async Task Search_AdvertisesTheConfiguredFeedOwnerAndProfileTemplate()
    {
        await SeedAsync(CreatePackage("Example", ("1.0.0", true)));
        const string template = "https://packages.example.test/profile/{owner}";
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FeedLinks:Owner", "DpaxTeam");
            builder.UseSetting("FeedLinks:OwnerDetails", template);
        });
        using var client = factory.CreateClient();
        var index = await client.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", Ct);
        var search = await client.GetFromJsonAsync<SearchResponseDto>("/v3/search", Ct);
        Assert.NotNull(index);
        Assert.NotNull(search);
        Assert.Equal(
            template,
            Assert
                .Single(index.Resources, resource =>
                    resource.Type == "OwnerDetailsUriTemplate/6.11.0"
                )
                .Id
        );
        var package = Assert.Single(search.Data);
        Assert.Equal("DpaxTeam", Assert.Single(package.Owners));
        Assert.Equal(["Alice", "Bob"], package.Authors);
    }

    [Fact]
    public async Task Search_ListsEligibleVersionsWithRegistrationLinksAndDownloads()
    {
        var package = CreatePackage(
            "Example",
            ("1.10.0+build", true),
            ("1.9.0", true),
            ("2.0.0", false)
        );
        package.Versions.First().DownloadCount = 32;
        await SeedAsync(package);

        var result = Assert.Single((await SearchAsync("?semVerLevel=2.0.0")).Data);
        const string registration = "https://localhost/v3/registration/example/";
        Assert.Equal(registration + "index.json", result.Registration);
        Assert.Equal(["1.9.0", "1.10.0+build"], result.Versions.Select(version => version.Version));
        Assert.Equal(registration + "1.10.0.json", result.Versions[1].Id);
        Assert.Equal(32L, result.Versions[1].Downloads);

        using var request = new HttpRequestMessage(HttpMethod.Head, "/v3/search");
        using var response = await _client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task Search_PackageTypeUsesLatestEligibleVersionAndFiltersBeforePaging()
    {
        var mixed = CreatePackage(
            "Ambiguous",
            ("1.0.0", true),
            ("2.0.0", true),
            ("3.0.0-beta", true)
        );
        mixed.Versions.First().PackageTypes = ["DotnetTool"];
        mixed.Versions.Last().PackageTypes = ["DotnetTool"];
        var first = CreatePackage("First.Tool", ("1.0.0", true));
        first.Versions.Single().PackageTypes = ["DotnetTool", "Custom"];
        var second = CreatePackage("Second.Tool", ("1.0.0", true));
        second.Versions.Single().PackageTypes = ["DotnetTool"];
        await SeedAsync(mixed, first, second);

        var stable = await SearchAsync("?packageType=dOtNeTtOoL&skip=1&take=1");
        Assert.Equal(2, stable.TotalHits);
        Assert.Equal("Second.Tool", Assert.Single(stable.Data).Id);

        var preview = await SearchAsync("?packageType=dotnettool&prerelease=true");
        Assert.Equal(3, preview.TotalHits);
        Assert.Equal("3.0.0-beta", preview.Data[0].Version);
        Assert.Equal(
            ["DotnetTool", "Custom"],
            preview.Data[1].PackageTypes.Select(type => type.Name)
        );

        var dependency = await SearchAsync("?packageType=Dependency");
        Assert.Equal("Ambiguous", Assert.Single(dependency.Data).Id);
        Assert.Empty((await SearchAsync("?packageType=Missing")).Data);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?q=")]
    [InlineData("?q=%20%20")]
    public async Task Search_WithoutQuery_BrowsesListedPackages(string parameters)
    {
        await SeedAsync(
            CreatePackage("Example", ("1.0.0", true)),
            CreatePackage("Hidden", ("1.0.0", false)),
            CreatePackage("Preview", ("1.0.0-beta", true)),
            CreatePackage("Empty")
        );

        var result = await SearchAsync(parameters);

        Assert.Equal(1, result.TotalHits);
        Assert.Equal("Example", Assert.Single(result.Data).Id);
    }

    [Theory]
    [InlineData("ExAmPlE", 1)]
    [InlineData("%20example%20", 1)]
    [InlineData("absent", 0)]
    public async Task Search_FiltersIdsIgnoringCase(string query, int matches)
    {
        await SeedAsync(
            CreatePackage("My.Example", ("1.0.0", true)),
            CreatePackage("Other", ("1.0.0", true))
        );

        var result = await SearchAsync($"?q={query}");

        Assert.Equal(matches, result.TotalHits);
        Assert.Equal(matches, result.Data.Count);
        if (matches > 0)
            Assert.Equal("My.Example", Assert.Single(result.Data).Id);
    }

    [Theory]
    [InlineData(false, "1.10.0")]
    [InlineData(true, "2.0.0-beta")]
    public async Task Search_ReturnsLatestEligibleVersionAndItsMetadata(
        bool prerelease,
        string expectedVersion
    )
    {
        await SeedAsync(
            CreatePackage(
                "Example",
                ("1.9.0", true),
                ("1.10.0", true),
                ("2.0.0-beta", true),
                ("3.0.0", false)
            )
        );

        var result = await SearchAsync($"?q=example&prerelease={prerelease}");

        Assert.Equal(1, result.TotalHits);
        var package = Assert.Single(result.Data);
        Assert.Equal(expectedVersion, package.Version);
        Assert.Equal($"Description {expectedVersion}", package.Description);
        Assert.Equal($"Title {expectedVersion}", package.Title);
        Assert.Equal(new[] { "Alice", "Bob" }, package.Authors);
        Assert.Equal(new[] { "first", "second", "third" }, package.Tags);
    }

    [Theory]
    [InlineData(1, "Beta")]
    [InlineData(10, null)]
    public async Task Search_PagesPackagesAndCountsAllMatches(int skip, string? expectedId)
    {
        await SeedAsync(
            CreatePackage("Gamma", ("1.0.0", true)),
            CreatePackage("Alpha", ("1.0.0", true), ("2.0.0", true)),
            CreatePackage("Beta", ("1.0.0", true))
        );

        var result = await SearchAsync($"?skip={skip}&take=1");

        Assert.Equal(3, result.TotalHits);
        if (expectedId is null)
            Assert.Empty(result.Data);
        else
            Assert.Equal(expectedId, Assert.Single(result.Data).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Search_TotalDownloads_IncludesAllVersionsRegardlessOfFilters(bool prerelease)
    {
        var package = CreatePackage(
            "Example",
            ("1.0.0", true),
            ("2.0.0-beta", true),
            ("3.0.0", false)
        );
        long count = 10;
        foreach (var version in package.Versions)
        {
            version.DownloadCount = count;
            count += 10;
        }
        await SeedAsync(package);

        var result = await SearchAsync($"?q=example&prerelease={prerelease}");

        Assert.Equal(60L, Assert.Single(result.Data).TotalDownloads);
    }

    [Theory]
    [InlineData("?skip=-1")]
    [InlineData("?take=0")]
    [InlineData("?take=-1")]
    public async Task Search_InvalidPaging_ReturnsBadRequest(string parameters)
    {
        using var response = await _client.GetAsync("/v3/search" + parameters, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("&prerelease=true", 3)]
    [InlineData("&semVerLevel=2.0.0", 3)]
    [InlineData("&prerelease=true&semVerLevel=2.0.0", 5)]
    public async Task Autocomplete_MatchesAndPagesIds(string options, int totalHits)
    {
        await SeedAsync(
            CreatePackage("Example.A", ("1.0.0", true), ("2.0.0", true)),
            CreatePackage("Example.B", ("1.0.0", true)),
            CreatePackage("Example.Hidden", ("1.0.0", false)),
            CreatePackage("Example.Metadata", ("1.0.0+build", true)),
            CreatePackage("Example.Preview", ("1.0.0-beta", true)),
            CreatePackage("Example.SemVer2Preview", ("1.0.0-beta.1", true)),
            CreatePackage("Other", ("1.0.0", true))
        );

        var result = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
            "/v3/autocomplete?q=%20ExAmPlE%20&skip=1&take=1" + options,
            Ct
        );
        Assert.NotNull(result);
        Assert.Equal(totalHits, result.TotalHits);
        Assert.Equal("Example.B", Assert.Single(result.Data));
    }

    [Theory]
    [InlineData("", new[] { "1.9.0", "1.10.0" })]
    [InlineData("&prerelease=true", new[] { "1.9.0", "1.10.0", "2.0.0-beta" })]
    [InlineData("&semVerLevel=2.0.0", new[] { "1.9.0", "1.10.0", "4.0.0+build" })]
    [InlineData(
        "&prerelease=true&semVerLevel=2.0.0",
        new[] { "1.9.0", "1.10.0", "2.0.0-beta", "3.0.0-beta.2", "3.0.0-beta.10", "4.0.0+build" }
    )]
    public async Task Autocomplete_ReturnsListedVersionsInVersionOrder(
        string options,
        string[] expected
    )
    {
        await SeedAsync(
            CreatePackage(
                "Example",
                ("1.10.0", true),
                ("1.9.0", true),
                ("2.0.0-beta", true),
                ("3.0.0-beta.10", true),
                ("3.0.0-beta.2", true),
                ("4.0.0+build", true),
                ("5.0.0", false)
            ),
            CreatePackage("Example.Other", ("1.0.0", true))
        );

        using var result = JsonDocument.Parse(
            await _client.GetStringAsync("/v3/autocomplete?id=EXAMPLE" + options, Ct)
        );
        Assert.False(result.RootElement.TryGetProperty("totalHits", out _));
        Assert.Equal(expected, result.RootElement.GetProperty("data").Deserialize<string[]>());
    }

    [Theory]
    [InlineData("?skip=-1")]
    [InlineData("?take=0")]
    public async Task Autocomplete_InvalidPaging_ReturnsBadRequest(string options)
    {
        using var response = await _client.GetAsync("/v3/autocomplete" + options, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Autocomplete_AppliesPackageTypeToIdSuggestionsBeforePaging()
    {
        var first = CreatePackage("First.Tool", ("1.0.0", true));
        first.Versions.Single().PackageTypes = ["DotnetTool"];
        var second = CreatePackage("Second.Tool", ("1.0.0", true));
        second.Versions.Single().PackageTypes = ["DotnetTool", "Custom"];
        await SeedAsync(CreatePackage("Dependency", ("1.0.0", true)), first, second);

        var result = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
            "/v3/autocomplete?packageType=dotnettool&skip=1&take=1",
            Ct
        );
        Assert.NotNull(result);
        Assert.Equal(2, result.TotalHits);
        Assert.Equal("Second.Tool", Assert.Single(result.Data));

        var versions = await _client.GetFromJsonAsync<AutocompleteResponseDto>(
            "/v3/autocomplete?id=Dependency&packageType=dotnettool",
            Ct
        );
        Assert.NotNull(versions);
        Assert.Equal("1.0.0", Assert.Single(versions.Data));
    }

    private async Task<SearchResponseDto> SearchAsync(string parameters)
    {
        using var response = await _client.GetAsync("/v3/search" + parameters, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<SearchResponseDto>(Ct);
        Assert.NotNull(result);
        return result;
    }

    private async Task SeedAsync(params Package[] packages)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<DpaxDbContext>();
        database.Packages.AddRange(packages);
        await database.SaveChangesAsync(Ct);
    }

    private static Package CreatePackage(
        string id,
        params (string Version, bool Listed)[] versions
    ) =>
        new()
        {
            NormalizedId = id.ToLowerInvariant(),
            DisplayId = id,
            Versions = versions
                .Select(version => new PackageVersion
                {
                    Version = version.Version,
                    NormalizedVersion = NuGetVersion
                        .Parse(version.Version)
                        .ToNormalizedString()
                        .ToLowerInvariant(),
                    IsPrerelease = NuGetVersion.Parse(version.Version).IsPrerelease,
                    IsListed = version.Listed,
                    Authors = "Alice, Bob",
                    Description = $"Description {version.Version}",
                    Title = $"Title {version.Version}",
                    Tags = "first second;third",
                })
                .ToList(),
        };

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        _directory.Delete(recursive: true);
    }
}
