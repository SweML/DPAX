using System.Diagnostics;
using Dpax.Dtos;
using Dpax.Persistence;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public class SearchService(ILogger<SearchService> logger, DpaxDbContext dbContext)
{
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
        int take = Math.Min(searchRequestDto.Take, 1000);
        var query = searchRequestDto.Q?.Trim().ToLowerInvariant();
        var candidatePackages = dbContext
            .Packages.AsNoTracking()
            .Where(package =>
                package.Versions.Any(version =>
                    version.IsListed && (searchRequestDto.Prerelease || !version.IsPrerelease)
                )
            );

        if (!string.IsNullOrEmpty(query))
        {
            candidatePackages = candidatePackages.Where(package =>
                package.NormalizedId.Contains(query)
            );
        }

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
}
