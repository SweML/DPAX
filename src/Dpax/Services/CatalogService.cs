using System.Security.Cryptography;
using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Services.Package;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Services;

internal sealed class CatalogService(
    DpaxDbContext database,
    IStorageService storage,
    IOptions<PackageOptions> options
)
{
    private const int PageSize = 128;
    private const string PackageDetails = "PackageDetails";

    public async Task<CatalogIndexDto> GetIndexAsync(string baseUrl, CancellationToken ct)
    {
        var summaries = database
            .CatalogEvents.GroupBy(entry => (entry.Sequence - 1) / PageSize)
            .Select(entries => new
            {
                Number = entries.Key,
                Latest = entries.Max(entry => entry.Sequence),
                Count = entries.Count(),
            });
        var pages = await (
            from summary in summaries
            join entry in database.CatalogEvents on summary.Latest equals entry.Sequence
            orderby summary.Number
            select new
            {
                summary.Number,
                summary.Count,
                entry.Id,
                entry.CommittedAtUtcTicks,
            }
        ).ToListAsync(ct);

        var items = pages
            .Select(page => new CatalogPageSummaryDto(
                $"{baseUrl}page/{page.Number}.json",
                page.Id,
                Utc(page.CommittedAtUtcTicks),
                page.Count
            ))
            .ToArray();
        return new CatalogIndexDto(
            items.LastOrDefault()?.CommitId ?? Guid.Empty,
            items.LastOrDefault()?.CommitTimeStamp ?? DateTimeOffset.UnixEpoch,
            items.Length,
            items
        );
    }

    public async Task<CatalogPageDto?> GetPageAsync(long page, string baseUrl, CancellationToken ct)
    {
        if (page < 0 || page >= long.MaxValue / PageSize)
            return null;

        long start = page * PageSize + 1;
        var entries = await database
            .CatalogEvents.Where(entry =>
                entry.Sequence >= start && entry.Sequence < start + PageSize
            )
            .OrderBy(entry => entry.Sequence)
            .Select(entry => new
            {
                entry.Id,
                entry.CommittedAtUtcTicks,
                entry.PackageVersion.Package.DisplayId,
                entry.PackageVersion.Version,
            })
            .ToListAsync(ct);
        if (entries.Count == 0)
            return null;

        var items = entries
            .Select(entry => new CatalogItemDto(
                LeafUrl(baseUrl, entry.Id),
                "nuget:" + PackageDetails,
                entry.Id,
                Utc(entry.CommittedAtUtcTicks),
                entry.DisplayId,
                NuGetVersion.Parse(entry.Version).ToFullString()
            ))
            .ToArray();
        return new CatalogPageDto(
            items[^1].CommitId,
            items[^1].CommitTimeStamp,
            items.Length,
            baseUrl + "index.json",
            items
        );
    }

    public async Task<CatalogPackageDetailsDto?> GetLeafAsync(
        Guid id,
        string baseUrl,
        CancellationToken ct
    )
    {
        var entry = await database
            .CatalogEvents.AsNoTracking()
            .Include(entry => entry.PackageVersion)
                .ThenInclude(version => version.Package)
            .SingleOrDefaultAsync(entry => entry.Id == id, ct);
        if (entry is null)
            return null;

        var version = entry.PackageVersion;
        var identity = new PackageIdentity(version.Package.NormalizedId, version.NormalizedVersion);
        await using var package = await storage.GetObjectAsync(identity.StoragePath, ct);
        if (package is null)
            return null;

        var dependencies = PackageReader.ReadDependencyGroups(
            package,
            options.Value.MaxManifestBytes
        );
        string? hash = version.PackageSha512;
        if (hash is null)
        {
            package.Position = 0;
            hash = Convert.ToBase64String(await SHA512.HashDataAsync(package, ct));
        }
        return new CatalogPackageDetailsDto(
            LeafUrl(baseUrl, entry.Id),
            PackageDetails,
            entry.Id,
            Utc(entry.CommittedAtUtcTicks),
            version.Package.DisplayId,
            NuGetVersion.Parse(version.Version).ToFullString(),
            version.PublishedAtUtc,
            Utc(entry.PublishedAtUtcTicks),
            entry.Listed,
            hash,
            "SHA512",
            version.PackageSizeBytes,
            version.Authors,
            version.Description,
            version.Title,
            version.ProjectUrl,
            dependencies
        );
    }

    private static DateTimeOffset Utc(long ticks) => new(ticks, TimeSpan.Zero);

    private static string LeafUrl(string baseUrl, Guid id) => $"{baseUrl}data/{id:D}.json";
}
