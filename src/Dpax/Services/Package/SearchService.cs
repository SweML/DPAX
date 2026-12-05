using System.Diagnostics;
using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public class SearchService(
    ILogger<SearchService> logger,
    DpaxDbContext dbContext,
    IOptions<FeedLinkOptions> feedLinks,
    VulnerabilityFeed? vulnerabilityFeed = null
)
{
    private const int MaxPageSize = 1000;

    public async Task<SearchResponseDto> SearchPackagesAsync(
        SearchRequestDto searchRequestDto,
        CancellationToken ct,
        string? registrationBaseUrl = null,
        string? contentBaseUrl = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(
            searchRequestDto.Skip,
            nameof(searchRequestDto.Skip)
        );
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            searchRequestDto.Take,
            nameof(searchRequestDto.Take)
        );
        ct.ThrowIfCancellationRequested();

        long startedAt = Stopwatch.GetTimestamp();
        int take = Math.Min(searchRequestDto.Take, MaxPageSize);
        var query = searchRequestDto.Q?.Trim().ToLowerInvariant();
        var eligibleVersions = EligibleVersions(
            searchRequestDto.Prerelease,
            searchRequestDto.SemVerLevel
        );
        var candidatePackages = MatchingPackages(query, eligibleVersions, searchMetadata: true);

        var (totalHits, page) = await PagePackagesAsync(
            candidatePackages,
            eligibleVersions,
            searchRequestDto.PackageType,
            searchRequestDto.Skip,
            take,
            ct,
            scanMatches: !string.IsNullOrEmpty(query)
        );

        var projection = page.Select(package => new
        {
            package.DisplayId,
            package.NormalizedId,
            TotalDownloads = package.Versions.Sum(version => version.DownloadCount),
            Versions = eligibleVersions.Where(version => version.PackageId == package.Id).ToList(),
        });
        var packages = await projection.ToListAsync(ct);
        string? owner = feedLinks.Value.Owner?.Trim();
        IReadOnlyList<string> owners = string.IsNullOrEmpty(owner) ? [] : [owner];

        var data = packages
            .Select(package =>
            {
                var versions = package
                    .Versions.Select(entry =>
                        (Entry: entry, Version: NuGetVersion.Parse(entry.Version))
                    )
                    .OrderBy(item => item.Version, VersionComparer.VersionRelease)
                    .ToArray();
                var latest = versions[^1];
                string registration = $"{registrationBaseUrl}{package.NormalizedId}/";
                return new SearchResultDto
                {
                    Id = package.DisplayId,
                    Version = latest.Version.ToFullString(),
                    Description = latest.Entry.Description,
                    Title = latest.Entry.Title,
                    ProjectUrl = latest.Entry.ProjectUrl,
                    IconUrl = PackageAssetLinks.Resolve(
                        latest.Entry.IconLink,
                        contentBaseUrl,
                        package.NormalizedId,
                        latest.Entry.NormalizedVersion
                    ),
                    LicenseUrl = PackageAssetLinks.Resolve(
                        latest.Entry.LicenseLink,
                        contentBaseUrl,
                        package.NormalizedId,
                        latest.Entry.NormalizedVersion
                    ),
                    Registration = registration + "index.json",
                    Owners = owners,
                    Vulnerabilities = vulnerabilityFeed?.ForVersion(
                        package.NormalizedId,
                        latest.Version
                    ) ?? [],
                    Versions = versions
                        .Select(item => new SearchVersionDto
                        {
                            Id = registration + item.Entry.NormalizedVersion + ".json",
                            Version = item.Version.ToFullString(),
                            Downloads = item.Entry.DownloadCount,
                        })
                        .ToArray(),
                    TotalDownloads = package.TotalDownloads,
                    PackageTypes = (latest.Entry.PackageTypes ?? [])
                        .Select(name => new PackageTypeDto { Name = name })
                        .ToArray(),
                    Authors = latest.Entry.Authors.Split(
                        [',', ';'],
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                    ),
                    Tags = (latest.Entry.Tags ?? string.Empty).Split(
                        [' ', ';', '\t', '\r', '\n'],
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                    ),
                };
            })
            .ToList();

        logger.LogDebug(
            "Package search completed in {ElapsedMilliseconds:F1} ms: {ResultCount}/{TotalHits} packages "
                + "(query: {Query}, skip: {Skip}, take: {Take}, prerelease: {Prerelease})",
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
            data.Count,
            totalHits,
            query,
            searchRequestDto.Skip,
            take,
            searchRequestDto.Prerelease
        );

        return new SearchResponseDto { TotalHits = totalHits, Data = data };
    }

    private async Task<(
        int TotalHits,
        IQueryable<Persistence.Entities.Package> Page
    )> PagePackagesAsync(
        IQueryable<Persistence.Entities.Package> packages,
        IQueryable<PackageVersion> eligibleVersions,
        string? packageType,
        int skip,
        int take,
        CancellationToken ct,
        bool scanMatches = false
    )
    {
        var ordered = packages.OrderBy(package => package.NormalizedId);
        packageType = packageType?.Trim();
        if (string.IsNullOrEmpty(packageType) && !scanMatches)
            return (await packages.CountAsync(ct), ordered.Skip(skip).Take(take));

        int totalHits = 0;
        var ids = new List<Guid>(take);
        if (string.IsNullOrEmpty(packageType))
        {
            await foreach (
                var id in ordered
                    .Select(package => package.Id)
                    .AsAsyncEnumerable()
                    .WithCancellation(ct)
            )
                AddMatch(id);
        }
        else
        {
            var candidates = ordered.Select(package => new
            {
                package.Id,
                Versions = eligibleVersions
                    .Where(version => version.PackageId == package.Id)
                    .Select(version => new { version.NormalizedVersion, version.PackageTypes })
                    .ToList(),
            });

            // NuGet defines a package's type from its latest version after the other filters.
            await foreach (var candidate in candidates.AsAsyncEnumerable().WithCancellation(ct))
            {
                var latest = candidate.Versions.MaxBy(
                    version => NuGetVersion.Parse(version.NormalizedVersion),
                    VersionComparer.VersionRelease
                )!;
                if (
                    latest.PackageTypes?.Contains(packageType, StringComparer.OrdinalIgnoreCase)
                    == true
                )
                    AddMatch(candidate.Id);
            }
        }

        var pageIds = ids.ToArray();
        var page = MatchingPackages(null, eligibleVersions)
            .Where(package => pageIds.Contains(package.Id))
            .OrderBy(package => package.NormalizedId);
        return (totalHits, page);

        void AddMatch(Guid id)
        {
            if (totalHits >= skip && ids.Count < take)
                ids.Add(id);
            totalHits++;
        }
    }

    public async Task<AutocompleteResponseDto> AutocompleteAsync(
        AutocompleteRequestDto request,
        CancellationToken ct
    )
    {
        var versions = EligibleVersions(request.Prerelease, request.SemVerLevel);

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
            return new AutocompleteResponseDto(sorted);
        }

        var packages = MatchingPackages(request.Q?.Trim().ToLowerInvariant(), versions);
        var (total, page) = await PagePackagesAsync(
            packages,
            versions,
            request.PackageType,
            request.Skip,
            Math.Min(request.Take, MaxPageSize),
            ct
        );

        return new AutocompleteResponseDto(
            await page.Select(package => package.DisplayId).ToListAsync(ct),
            total
        );
    }

    private IQueryable<PackageVersion> EligibleVersions(bool prerelease, string? semVerLevel)
    {
        var versions = dbContext
            .PackageVersions.AsNoTracking()
            .Where(version => version.IsListed && (prerelease || !version.IsPrerelease));

        if (NuGetVersion.TryParse(semVerLevel, out var level) && level >= new NuGetVersion(2, 0, 0))
            return versions;

        // Versions whose manifests cannot be backfilled still carry their own version string.
        return versions.Where(version =>
            version.RequiresSemVer2 != true
            && (
                version.RequiresSemVer2 == false
                || (
                    !version.Version.Contains("+")
                    && (
                        !version.IsPrerelease
                        || !version
                            .Version.Substring(version.Version.IndexOf("-") + 1)
                            .Contains(".")
                    )
                )
            )
        );
    }

    private IQueryable<Persistence.Entities.Package> MatchingPackages(
        string? query,
        IQueryable<PackageVersion> versions,
        bool searchMetadata = false
    )
    {
        var packages = dbContext.Packages.AsNoTracking();
        if (string.IsNullOrEmpty(query))
            return packages.Where(package =>
                versions.Any(version => version.PackageId == package.Id)
            );

        var ids = packages.Where(package =>
            package.NormalizedId.Contains(query)
            && versions.Any(version => version.PackageId == package.Id)
        );
        if (!searchMetadata)
            return ids;

        // Compute metadata matches once so SQLite can reuse them for the package lookup.
        var metadataMatches = versions
            .Where(version =>
                version.Description.ToLower().Contains(query)
                || (version.Title != null && version.Title.ToLower().Contains(query))
                || (version.Tags != null && version.Tags.ToLower().Contains(query))
            )
            .Select(version => version.PackageId);
        return packages.Where(package =>
            metadataMatches.Contains(package.Id)
            || (
                package.NormalizedId.Contains(query)
                && versions.Any(version => version.PackageId == package.Id)
            )
        );
    }
}
