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
        CancellationToken ct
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
        var candidatePackages = MatchingPackages(
            query,
            EligibleVersions(searchRequestDto.Prerelease)
        );

        int totalHits = await candidatePackages.CountAsync(ct);
        var packages = await candidatePackages
            .OrderBy(package => package.NormalizedId)
            .Skip(searchRequestDto.Skip)
            .Take(take)
            .Select(package => new
            {
                package.DisplayId,
                TotalDownloads = package.Versions.Sum(version => version.DownloadCount),
                Versions = package
                    .Versions.Where(version =>
                        version.IsListed && (searchRequestDto.Prerelease || !version.IsPrerelease)
                    )
                    .ToList(),
            })
            .ToListAsync(ct);

        var data = packages
            .Select(package =>
            {
                // Version strings cannot be sorted lexically (for example, 1.10.0 is newer than 1.9.0).
                var latest = package.Versions.MaxBy(
                    version => NuGetVersion.Parse(version.NormalizedVersion),
                    VersionComparer.VersionRelease
                )!;
                return new SearchResultDto
                {
                    Id = package.DisplayId,
                    Version = latest.Version,
                    Description = latest.Description,
                    Title = latest.Title,
                    TotalDownloads = package.TotalDownloads,
                    Authors = latest.Authors.Split(
                        [',', ';'],
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                    ),
                    Tags = (latest.Tags ?? string.Empty).Split(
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

    public async Task<AutocompleteResponseDto> AutocompleteAsync(
        AutocompleteRequestDto request,
        CancellationToken ct
    )
    {
        var versions = EligibleVersions(request.Prerelease);
        if (
            !NuGetVersion.TryParse(request.SemVerLevel, out var level)
            || level < new NuGetVersion(2, 0, 0)
        )
        {
            // Metadata or dot-separated prerelease labels require SemVer 2.
            versions = versions.Where(version =>
                !version.Version.Contains("+")
                && (
                    !version.IsPrerelease
                    || !version.Version.Substring(version.Version.IndexOf("-") + 1).Contains(".")
                )
            );
        }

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

    private IQueryable<PackageVersion> EligibleVersions(bool prerelease) =>
        dbContext
            .PackageVersions.AsNoTracking()
            .Where(version => version.IsListed && (prerelease || !version.IsPrerelease));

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
