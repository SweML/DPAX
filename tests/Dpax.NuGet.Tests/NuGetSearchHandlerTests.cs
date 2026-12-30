using Dpax.NuGet.Contracts;
using Dpax.NuGet.Dtos;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Dpax.NuGet.Tests;

public sealed class NuGetSearchHandlerTests
{
    private static CancellationToken Ct =>
        TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_MapsQueryAndBuildsRegistrationLinks()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("packages.example.test");
        context.Request.PathBase = "/api";
        var original = new PackageSearchVersion(
            "1.0.0",
            "1.0.0",
            3,
            "Original",
            null,
            null,
            "Alice",
            null,
            []
        );
        var latest = original with
        {
            Version = "2.0.0-rc.1+build",
            NormalizedVersion = "2.0.0-rc.1",
            Downloads = 4,
            Description = "Latest",
            Authors = " Alice, ; Bob ",
            Tags = " example;tool\tpreview ",
            PackageTypes = ["DotnetTool"],
        };
        var search = new PackageSearchStub
        {
            Page = new PackageSearchPage(
                12,
                [
                    new PackageSearchMatch(
                        "Example.Tools",
                        "example.tools",
                        10,
                        [original, latest]
                    ),
                ]
            ),
        };

        var response = await NuGetHandlers.Search(
            new SearchRequestDto("tools", 2, 4, true, "2.0.0", "DotnetTool"),
            context,
            search,
            Ct
        );

        Assert.Equal(
            new PackageSearchQuery("tools", 2, 4, true, "2.0.0", "DotnetTool"),
            search.SearchQuery
        );
        var body = Assert.IsType<Ok<SearchResponseDto>>(response).Value!;
        Assert.Equal(12, body.TotalHits);
        var entry = Assert.Single(body.Data);
        const string registration =
            "https://packages.example.test/api/v3/registration/example.tools/";
        Assert.Equal("Example.Tools", entry.Id);
        Assert.Equal(registration + "index.json", entry.Registration);
        Assert.Equal(latest.Version, entry.Version);
        Assert.Equal(latest.Description, entry.Description);
        Assert.Equal(10, entry.TotalDownloads);
        Assert.Equal(["Alice", "Bob"], entry.Authors);
        Assert.Equal(["example", "tool", "preview"], entry.Tags);
        Assert.Equal("DotnetTool", Assert.Single(entry.PackageTypes).Name);
        Assert.Equal(
            [registration + "1.0.0.json", registration + "2.0.0-rc.1.json"],
            entry.Versions.Select(version => version.Id)
        );
    }

    [Theory]
    [InlineData(-1, 20)]
    [InlineData(0, 0)]
    public async Task HeadSearch_RejectsInvalidPagingBeforeCallingSearch(
        int skip,
        int take
    )
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Head;
        var search = new PackageSearchStub();

        var response = await NuGetHandlers.Search(
            new SearchRequestDto(Skip: skip, Take: take),
            context,
            search,
            Ct
        );

        Assert.IsType<BadRequest<string>>(response);
        Assert.Null(search.SearchQuery);
    }

    [Fact]
    public async Task HeadSearch_ReturnsHeadersWithoutCallingSearch()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Head;
        var search = new PackageSearchStub();

        var response = await NuGetHandlers.Search(new(), context, search, Ct);

        Assert.IsType<Ok>(response);
        Assert.Equal(
            "application/json; charset=utf-8",
            context.Response.ContentType
        );
        Assert.Null(search.SearchQuery);
    }

    [Fact]
    public async Task Autocomplete_ForwardsExactIdWithoutApplyingPaging()
    {
        var search = new PackageSearchStub
        {
            AutocompleteResult = new PackageAutocompleteResult(["1.0.0"]),
        };

        var response = await NuGetHandlers.Autocomplete(
            new AutocompleteRequestDto(
                Id: "Example.Tools",
                Take: 0,
                SemVerLevel: "2.0.0"
            ),
            search,
            Ct
        );

        Assert.Equal(
            new PackageAutocompleteQuery(
                null,
                "Example.Tools",
                0,
                0,
                false,
                "2.0.0",
                null
            ),
            search.AutocompleteQuery
        );
        var body = Assert.IsType<Ok<AutocompleteResponseDto>>(response).Value!;
        Assert.Equal("1.0.0", Assert.Single(body.Data));
        Assert.Null(body.TotalHits);
    }

    private sealed class PackageSearchStub : IPackageSearch
    {
        public PackageSearchPage Page { get; init; } = new(0, []);
        public PackageAutocompleteResult AutocompleteResult { get; init; } =
            new([]);
        public PackageSearchQuery? SearchQuery { get; private set; }
        public PackageAutocompleteQuery? AutocompleteQuery { get; private set; }

        public Task<PackageSearchPage> SearchPackagesAsync(
            PackageSearchQuery query,
            CancellationToken ct
        )
        {
            SearchQuery = query;
            return Task.FromResult(Page);
        }

        public Task<PackageAutocompleteResult> AutocompleteAsync(
            PackageAutocompleteQuery query,
            CancellationToken ct
        )
        {
            AutocompleteQuery = query;
            return Task.FromResult(AutocompleteResult);
        }
    }
}
