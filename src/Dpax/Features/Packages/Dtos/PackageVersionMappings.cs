using System.Linq.Expressions;
using Dpax.Persistence.Entities;

namespace Dpax.Features.Packages.Dtos;

internal static class PackageVersionMappings
{
    internal static readonly Expression<
        Func<PackageVersion, LatestListedVersionDto>
    > LatestListed = version => new LatestListedVersionDto(
        version.NormalizedVersion,
        version.Authors,
        version.Title,
        version.PublishedAtUtc
    );

    internal static readonly Expression<
        Func<PackageVersion, PackageVersionDto>
    > Summary = version => new PackageVersionDto
    {
        Id = version.Id,
        Version = version.NormalizedVersion,
        IsListed = version.IsListed,
        PublishedAtUtc = version.PublishedAtUtc,
        DownloadCount = version.DownloadCount,
    };

    internal static readonly Expression<
        Func<PackageVersion, PackageVersionDetailsDto>
    > Details = version => new PackageVersionDetailsDto
    {
        Id = version.Id,
        PackageName = version.Package.DisplayId,
        Version = version.Version,
        NormalizedVersion = version.NormalizedVersion,
        Description = version.Description,
        Tags = version.Tags,
        ProjectUrl = version.ProjectUrl,
        PackageTypes = version.PackageTypes,
        IsPrerelease = version.IsPrerelease,
        IsListed = version.IsListed,
        PublishedAtUtc = version.PublishedAtUtc,
        PackageSizeBytes = version.PackageSizeBytes,
        DownloadCount = version.DownloadCount,
    };

    internal static readonly Expression<
        Func<PackageVersion, LatestListedVersionDetailsDto>
    > LatestListedDetails = version => new LatestListedVersionDetailsDto
    {
        Id = version.Id,
        PackageName = version.Package.DisplayId,
        Version = version.Version,
        NormalizedVersion = version.NormalizedVersion,
        Authors = version.Authors,
        Title = version.Title,
        Description = version.Description,
        Tags = version.Tags,
        ProjectUrl = version.ProjectUrl,
        PackageTypes = version.PackageTypes,
        IsPrerelease = version.IsPrerelease,
        IsListed = version.IsListed,
        PublishedAtUtc = version.PublishedAtUtc,
        PackageSizeBytes = version.PackageSizeBytes,
        DownloadCount = version.DownloadCount,
    };
}
