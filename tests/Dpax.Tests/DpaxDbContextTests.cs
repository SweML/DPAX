using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dpax.Tests;

public sealed class DpaxDbContextTests
{
    [Fact]
    public async Task DownloadCountMigration_PreservesExistingVersionsAndDefaultsToZero()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection(
            "Data Source=:memory:"
        );
        await connection.OpenAsync(ct);
        await using var database = CreateContext(connection);
        await database
            .GetService<IMigrator>()
            .MigrateAsync(
                database.Database.GetMigrations().First(),
                ct
            );

        var packageId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        await database.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Packages (Id, NormalizedId, DisplayId)
            VALUES ({packageId}, 'example', 'Example')
            """,
            ct
        );
        await database.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO PackageVersions
                (Id, PackageId, Version, NormalizedVersion, IsPrerelease, Authors,
                 Description, IsListed, PublishedAtUtc, PackageSizeBytes)
            VALUES ({versionId}, {packageId}, '1.0.0', '1.0.0', 0, 'Alice',
                    'Existing package.', 1, 0, 100)
            """,
            ct
        );

        await database.Database.MigrateAsync(ct);

        var version = await database.PackageVersions.SingleAsync(ct);
        Assert.Equal(versionId, version.Id);
        Assert.Equal("Existing package.", version.Description);
        Assert.Equal(0L, version.DownloadCount);

        version.DownloadCount = 4_000_000_000L;
        await database.SaveChangesAsync(ct);
        database.ChangeTracker.Clear();
        Assert.Equal(
            4_000_000_000L,
            (
                await database.PackageVersions.SingleAsync(ct)
            ).DownloadCount
        );
    }

    [Fact]
    public async Task Versions_PersistIndependentMetadataAndListingState()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection(
            "Data Source=:memory:"
        );
        await connection.OpenAsync(ct);
        await using var database = CreateContext(connection);
        await database.Database.MigrateAsync(ct);

        var package = new Package
        {
            NormalizedId = "example",
            DisplayId = "Example",
        };
        var first = CreateVersion(package, "1.0.0", "Alice");
        var second = CreateVersion(package, "2.0.0", "Alice, Bob");
        first.PublishedAtUtc = new DateTimeOffset(
            2026,
            12,
            1,
            12,
            0,
            0,
            TimeSpan.FromHours(2)
        );
        second.PublishedAtUtc = first.PublishedAtUtc.AddDays(1);
        database.PackageVersions.AddRange(first, second);
        await database.SaveChangesAsync(ct);

        first.IsListed = false;
        await database.SaveChangesAsync(ct);
        database.ChangeTracker.Clear();

        var versions = await database
            .PackageVersions.Include(version => version.Package)
            .OrderBy(version => version.PublishedAtUtc)
            .ToArrayAsync(ct);

        Assert.Equal(2, versions.Length);
        Assert.Equal(first.Id, versions[0].Id);
        Assert.Equal(package.Id, versions[0].PackageId);
        Assert.Equal("Example", versions[0].Package.DisplayId);
        Assert.Equal("Alice", versions[0].Authors);
        Assert.False(versions[0].IsListed);
        Assert.Equal("Alice, Bob", versions[1].Authors);
        Assert.True(versions[1].IsListed);
        Assert.Equal(first.PublishedAtUtc, versions[0].PublishedAtUtc);
        Assert.Equal(TimeSpan.Zero, versions[0].PublishedAtUtc.Offset);
    }

    [Fact]
    public async Task Packages_RejectDuplicateNormalizedIds()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection(
            "Data Source=:memory:"
        );
        await connection.OpenAsync(ct);
        await using var database = CreateContext(connection);
        await database.Database.MigrateAsync(ct);

        database.Packages.Add(
            new Package
            {
                NormalizedId = "example",
                DisplayId = "Example",
            }
        );
        await database.SaveChangesAsync(ct);
        database.Packages.Add(
            new Package
            {
                NormalizedId = "EXAMPLE",
                DisplayId = "EXAMPLE",
            }
        );

        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            database.SaveChangesAsync(ct)
        );
        Assert.Equal(
            19,
            Assert
                .IsType<SqliteException>(error.InnerException)
                .SqliteErrorCode
        );
    }

    [Fact]
    public async Task Versions_AllowSameVersionAcrossPackagesButRejectDuplicatesWithinPackage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection(
            "Data Source=:memory:"
        );
        await connection.OpenAsync(ct);
        await using var database = CreateContext(connection);
        await database.Database.MigrateAsync(ct);

        var first = new Package
        {
            NormalizedId = "first",
            DisplayId = "First",
        };
        var second = new Package
        {
            NormalizedId = "second",
            DisplayId = "Second",
        };
        database.PackageVersions.AddRange(
            CreateVersion(first, "1.0.0-beta", "Alice"),
            CreateVersion(second, "1.0.0-beta", "Bob")
        );
        await database.SaveChangesAsync(ct);
        database.PackageVersions.Add(
            CreateVersion(first, "1.0.0-BETA", "Alice")
        );

        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            database.SaveChangesAsync(ct)
        );
        Assert.Equal(
            19,
            Assert
                .IsType<SqliteException>(error.InnerException)
                .SqliteErrorCode
        );
    }

    [Fact]
    public async Task Versions_RejectMissingPackage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection(
            "Data Source=:memory:"
        );
        await connection.OpenAsync(ct);
        await using var database = CreateContext(connection);
        await database.Database.MigrateAsync(ct);

        database.PackageVersions.Add(
            new PackageVersion
            {
                PackageId = Guid.NewGuid(),
                Version = "1.0.0",
                NormalizedVersion = "1.0.0",
                Authors = "Alice",
                Description = "Example package.",
            }
        );

        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            database.SaveChangesAsync(ct)
        );
        Assert.Equal(
            19,
            Assert
                .IsType<SqliteException>(error.InnerException)
                .SqliteErrorCode
        );
    }

    private static DpaxDbContext CreateContext(
        SqliteConnection connection
    ) =>
        new(
            new DbContextOptionsBuilder<DpaxDbContext>()
                .UseSqlite(connection)
                .Options
        );

    private static PackageVersion CreateVersion(
        Package package,
        string version,
        string authors
    ) =>
        new()
        {
            Package = package,
            Version = version,
            NormalizedVersion = version,
            Authors = authors,
            Description = "Example package.",
        };
}
