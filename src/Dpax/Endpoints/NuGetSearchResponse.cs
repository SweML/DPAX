using Dpax.Dtos;
using Dpax.Features.Packages;

namespace Dpax.Endpoints;

internal static class NuGetSearchResponse
{
    internal static SearchResponseDto Create(
        PackageSearchPage page,
        string registrationBaseUrl
    ) =>
        new()
        {
            TotalHits = page.TotalHits,
            Data = page
                .Data.Select(package =>
                    CreateMatch(package, registrationBaseUrl)
                )
                .ToList(),
        };

    private static SearchResultDto CreateMatch(
        PackageSearchMatch package,
        string registrationBaseUrl
    )
    {
        var latest = package.Versions[^1];
        string registration = $"{registrationBaseUrl}{package.NormalizedId}/";
        return new SearchResultDto
        {
            Id = package.Id,
            Version = latest.Version,
            Description = latest.Description,
            Title = latest.Title,
            ProjectUrl = latest.ProjectUrl,
            Registration = registration + "index.json",
            Versions = package
                .Versions.Select(version => new SearchVersionDto
                {
                    Id = registration + version.NormalizedVersion + ".json",
                    Version = version.Version,
                    Downloads = version.Downloads,
                })
                .ToArray(),
            TotalDownloads = package.TotalDownloads,
            PackageTypes = latest
                .PackageTypes.Select(name => new PackageTypeDto { Name = name })
                .ToArray(),
            Authors = latest.Authors.Split(
                [',', ';'],
                StringSplitOptions.RemoveEmptyEntries
                    | StringSplitOptions.TrimEntries
            ),
            Tags = (latest.Tags ?? string.Empty).Split(
                [' ', ';', '\t', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries
                    | StringSplitOptions.TrimEntries
            ),
        };
    }
}
