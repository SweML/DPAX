using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Services.Package;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NuGet.Versioning;

namespace Dpax.Tests;

public sealed class SearchServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new(
        "Data Source=:memory:"
    );
    private readonly DpaxDbContext _database;
    private readonly SearchService _service;
    private CancellationToken Ct =>
        TestContext.Current.CancellationToken;

    public SearchServiceTests()
    {
        _database = new DpaxDbContext(
            new DbContextOptionsBuilder<DpaxDbContext>()
                .UseSqlite(_connection)
                .Options
        );
        _service = new SearchService(
            NullLogger<SearchService>.Instance,
            _database
        );
    }

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        await _database.Database.MigrateAsync(Ct);
    }

    [Theory]
    [InlineData(false, "1.10.0")]
    [InlineData(true, "2.0.0-beta")]
    public async Task Search_SelectsLatestEligibleVersionAndSumsAllDownloads(
        bool prerelease,
        string expectedVersion
    )
    {
        var package = CreatePackage("Example");
        package.Versions =
        [
            CreateVersion("1.9.0", downloads: 10),
            CreateVersion("1.10.0", downloads: 20),
            CreateVersion("2.0.0-beta", downloads: 30),
            CreateVersion("3.0.0", downloads: 40, listed: false),
        ];
        _database.Packages.Add(package);
        await _database.SaveChangesAsync(Ct);

        var response = await _service.SearchPackagesAsync(
            new SearchRequestDto(
                Q: " ExAmPlE ",
                Prerelease: prerelease
            ),
            Ct
        );

        Assert.Equal(1, response.TotalHits);
        var result = Assert.Single(response.Data);
        Assert.Equal("Example", result.Id);
        Assert.Equal(expectedVersion, result.Version);
        Assert.Equal(
            $"Description {expectedVersion}",
            result.Description
        );
        Assert.Equal(new[] { "Alice", "Bob" }, result.Authors);
        Assert.Equal(100L, result.TotalDownloads);
    }

    [Fact]
    public async Task Search_CapsPageSizeAndPreservesTotalHits()
    {
        _database.Packages.AddRange(
            Enumerable
                .Range(0, 1002)
                .Select(index => CreatePackage($"Example{index:D4}"))
        );
        await _database.SaveChangesAsync(Ct);

        var response = await _service.SearchPackagesAsync(
            new SearchRequestDto(Skip: 1, Take: 2000),
            Ct
        );

        Assert.Equal(1002, response.TotalHits);
        Assert.Equal(1000, response.Data.Count);
        Assert.Equal("Example0001", response.Data[0].Id);
        Assert.Equal("Example1000", response.Data[^1].Id);
    }

    [Theory]
    [InlineData(-1, 20, "Skip")]
    [InlineData(0, 0, "Take")]
    [InlineData(0, -1, "Take")]
    public async Task Search_InvalidPaging_RejectsDirectCalls(
        int skip,
        int take,
        string parameter
    )
    {
        var error =
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                _service.SearchPackagesAsync(
                    new SearchRequestDto(Skip: skip, Take: take),
                    Ct
                )
            );

        Assert.Equal(parameter, error.ParamName);
    }

    [Fact]
    public async Task Search_WhenCancelled_PropagatesCancellation()
    {
        using var cancellation =
            CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _service.SearchPackagesAsync(
                new SearchRequestDto(),
                cancellation.Token
            )
        );
    }

    private static Package CreatePackage(string id) =>
        new()
        {
            NormalizedId = id.ToLowerInvariant(),
            DisplayId = id,
            Versions = [CreateVersion("1.0.0")],
        };

    private static PackageVersion CreateVersion(
        string version,
        long downloads = 0,
        bool listed = true
    ) =>
        new()
        {
            Version = version,
            NormalizedVersion = NuGetVersion
                .Parse(version)
                .ToNormalizedString()
                .ToLowerInvariant(),
            IsPrerelease = NuGetVersion.Parse(version).IsPrerelease,
            IsListed = listed,
            Authors = "Alice, Bob",
            Description = $"Description {version}",
            DownloadCount = downloads,
        };

    public async ValueTask DisposeAsync()
    {
        await _database.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
