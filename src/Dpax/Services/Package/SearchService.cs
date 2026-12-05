using System.Diagnostics;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public class SearchService(ILogger<SearchService> logger, DpaxDbContext dbContext)
{
    private const int MaxPageSize = 1000;

    public async Task<SearchResponseDto> SearchPackagesAsync(
        SearchRequestDto searchRequestDto,
        CancellationToken ct,
        string? registrationBaseUrl = null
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
        var candidatePackages = MatchingPackages(query, eligibleVersions);

        var ordered = candidatePackages.OrderBy(package => package.NormalizedId);
        IQueryable<Persistence.Entities.Package> page;
        int totalHits;
        if (string.IsNullOrWhiteSpace(searchRequestDto.PackageType))
        {
            totalHits = await candidatePackages.CountAsync(ct);
            page = ordered.Skip(searchRequestDto.Skip).Take(take);
        }
        else
        {
            var matches = await FindPackageTypePageAsync(
                ordered,
                eligibleVersions,
                searchRequestDto.PackageType.Trim(),
                searchRequestDto.Skip,
                take,
                ct
            );
            totalHits = matches.TotalHits;
            page = ordered.Where(package => matches.Ids.Contains(package.Id));
        }

        var projection = page.Select(package => new
        {
            package.DisplayId,
            package.NormalizedId,
            TotalDownloads = package.Versions.Sum(version => version.DownloadCount),
            Versions = eligibleVersions.Where(version => version.PackageId == package.Id).ToList(),
        });
        var packages = await projection.ToListAsync(ct);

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
                    Registration = registration + "index.json",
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

    private static async Task<(int TotalHits, Guid[] Ids)> FindPackageTypePageAsync(
        IQueryable<Persistence.Entities.Package> ordered,
        IQueryable<PackageVersion> eligibleVersions,
        string packageType,
        int skip,
        int take,
        CancellationToken ct
    )
    {
        int totalHits = 0;
        var ids = new List<Guid>(take);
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
                latest.PackageTypes?.Contains(packageType, StringComparer.OrdinalIgnoreCase) != true
            )
                continue;

            if (totalHits >= skip && ids.Count < take)
                ids.Add(candidate.Id);
            totalHits++;
        }

        return (totalHits, ids.ToArray());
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
        int total = await packages.CountAsync(ct);
        var ids = await packages
            .OrderBy(package => package.NormalizedId)
            .Skip(request.Skip)
            .Take(Math.Min(request.Take, MaxPageSize))
            .Select(package => package.DisplayId)
            .ToListAsync(ct);
        return new AutocompleteResponseDto(ids, total);
    }

    private IQueryable<PackageVersion> EligibleVersions(bool prerelease, string? semVerLevel)
    {
        var versions = dbContext
            .PackageVersions.AsNoTracking()
            .Where(version => version.IsListed && (prerelease || !version.IsPrerelease));

        if (NuGetVersion.TryParse(semVerLevel, out var level) && level >= new NuGetVersion(2, 0, 0))
            return versions;

        // Metadata or dot-separated prerelease labels require SemVer 2.
        return versions.Where(version =>
            !version.Version.Contains("+")
            && (
                !version.IsPrerelease
                || !version.Version.Substring(version.Version.IndexOf("-") + 1).Contains(".")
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
            .Where(package => versions.Any(version => version.PackageId == package.Id));
        return string.IsNullOrEmpty(query)
            ? packages
            : packages.Where(package => package.NormalizedId.Contains(query));
    }
}
