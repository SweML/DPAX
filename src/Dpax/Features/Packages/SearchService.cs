using System.Diagnostics;
using Dpax.NuGet.Contracts;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Features.Packages;

public class SearchService(
    ILogger<SearchService> logger,
    DpaxDbContext dbContext
) : IPackageSearch
{
    private const int MaxPageSize = 1000;

    public async Task<PackageSearchPage> SearchPackagesAsync(
        PackageSearchQuery options,
        CancellationToken ct
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(
            options.Skip,
            nameof(options.Skip)
        );
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            options.Take,
            nameof(options.Take)
        );
        ct.ThrowIfCancellationRequested();

        long startedAt = Stopwatch.GetTimestamp();
        int take = Math.Min(options.Take, MaxPageSize);
        var query = options.Q?.Trim().ToLowerInvariant();
        var eligibleVersions = EligibleVersions(
            options.Prerelease,
            options.SemVerLevel
        );
        var candidatePackages = MatchingPackages(query, eligibleVersions);

        var (totalHits, page) = await PagePackagesAsync(
            candidatePackages,
            eligibleVersions,
            options.PackageType,
            options.Skip,
            take,
            ct
        );

        var projection = page.Select(package => new
        {
            package.DisplayId,
            package.NormalizedId,
            TotalDownloads = package.Versions.Sum(version =>
                version.DownloadCount
            ),
            Versions = eligibleVersions
                .Where(version => version.PackageId == package.Id)
                .ToList(),
        });
        var packages = await projection.ToListAsync(ct);

        var data = packages
            .Select(package => new PackageSearchMatch(
                package.DisplayId,
                package.NormalizedId,
                package.TotalDownloads,
                package
                    .Versions.Select(entry =>
                        (
                            Entry: entry,
                            Version: NuGetVersion.Parse(entry.Version)
                        )
                    )
                    .OrderBy(
                        item => item.Version,
                        VersionComparer.VersionRelease
                    )
                    .Select(item => new PackageSearchVersion(
                        item.Version.ToFullString(),
                        item.Entry.NormalizedVersion,
                        item.Entry.DownloadCount,
                        item.Entry.Description,
                        item.Entry.Title,
                        item.Entry.ProjectUrl,
                        item.Entry.Authors,
                        item.Entry.Tags,
                        item.Entry.PackageTypes ?? []
                    ))
                    .ToArray()
            ))
            .ToList();

        logger.LogDebug(
            "Package search completed in {ElapsedMilliseconds:F1} ms: {ResultCount}/{TotalHits} packages "
                + "(query: {Query}, skip: {Skip}, take: {Take}, prerelease: {Prerelease})",
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
            data.Count,
            totalHits,
            query,
            options.Skip,
            take,
            options.Prerelease
        );

        return new PackageSearchPage(totalHits, data);
    }

    private static async Task<(
        int TotalHits,
        IQueryable<Persistence.Entities.Package> Page
    )> PagePackagesAsync(
        IQueryable<Persistence.Entities.Package> packages,
        IQueryable<PackageVersion> eligibleVersions,
        string? packageType,
        int skip,
        int take,
        CancellationToken ct
    )
    {
        var ordered = packages.OrderBy(package => package.NormalizedId);
        packageType = packageType?.Trim();
        if (string.IsNullOrEmpty(packageType))
            return (
                await packages.CountAsync(ct),
                ordered.Skip(skip).Take(take)
            );

        int totalHits = 0;
        var ids = new List<Guid>(take);
        var candidates = ordered.Select(package => new
        {
            package.Id,
            Versions = eligibleVersions
                .Where(version => version.PackageId == package.Id)
                .Select(version => new
                {
                    version.NormalizedVersion,
                    version.PackageTypes,
                })
                .ToList(),
        });

        // NuGet defines a package's type from its latest version after the other filters.
        await foreach (
            var candidate in candidates.AsAsyncEnumerable().WithCancellation(ct)
        )
        {
            var latest = candidate.Versions.MaxBy(
                version => NuGetVersion.Parse(version.NormalizedVersion),
                VersionComparer.VersionRelease
            )!;
            if (
                latest.PackageTypes?.Contains(
                    packageType,
                    StringComparer.OrdinalIgnoreCase
                ) != true
            )
                continue;

            if (totalHits >= skip && ids.Count < take)
                ids.Add(candidate.Id);
            totalHits++;
        }

        var pageIds = ids.ToArray();
        return (
            totalHits,
            ordered.Where(package => pageIds.Contains(package.Id))
        );
    }

    public async Task<PackageAutocompleteResult> AutocompleteAsync(
        PackageAutocompleteQuery request,
        CancellationToken ct
    )
    {
        var versions = EligibleVersions(
            request.Prerelease,
            request.SemVerLevel
        );

        if (!string.IsNullOrWhiteSpace(request.Id))
        {
            string id = request.Id.Trim().ToLowerInvariant();
            var matches = await versions
                .Where(version => version.Package.NormalizedId == id)
                .Select(version => version.Version)
                .ToListAsync(ct);

            var sorted = matches
                .Select(NuGetVersion.Parse)
                .OrderBy(version => version, VersionComparer.VersionRelease)
                .Select(version => version.ToFullString())
                .ToArray();
            return new PackageAutocompleteResult(sorted);
        }

        var packages = MatchingPackages(
            request.Q?.Trim().ToLowerInvariant(),
            versions
        );
        var (total, page) = await PagePackagesAsync(
            packages,
            versions,
            request.PackageType,
            request.Skip,
            Math.Min(request.Take, MaxPageSize),
            ct
        );

        return new PackageAutocompleteResult(
            await page.Select(package => package.DisplayId).ToListAsync(ct),
            total
        );
    }

    private IQueryable<PackageVersion> EligibleVersions(
        bool prerelease,
        string? semVerLevel
    )
    {
        var versions = dbContext
            .PackageVersions.AsNoTracking()
            .Where(version =>
                version.IsListed && (prerelease || !version.IsPrerelease)
            );

        if (
            NuGetVersion.TryParse(semVerLevel, out var level)
            && level >= new NuGetVersion(2, 0, 0)
        )
            return versions;

        // Metadata or dot-separated prerelease labels require SemVer 2.
        return versions.Where(version =>
            !version.Version.Contains("+")
            && (
                !version.IsPrerelease
                || !version
                    .Version.Substring(version.Version.IndexOf("-") + 1)
                    .Contains(".")
            )
        );
    }

    private IQueryable<Persistence.Entities.Package> MatchingPackages(
        string? query,
        IQueryable<PackageVersion> versions
    )
    {
        var packages = dbContext
            .Packages.AsNoTracking()
            .Where(package =>
                versions.Any(version => version.PackageId == package.Id)
            );
        return string.IsNullOrEmpty(query)
            ? packages
            : packages.Where(package => package.NormalizedId.Contains(query));
    }
}
