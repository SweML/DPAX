using Dpax.NuGet.Contracts;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Features.Packages;

public sealed class PackageRegistrationService(DpaxDbContext database)
    : IPackageMetadata
{
    public async Task<IReadOnlyList<PackageVersionMetadata>> GetVersionsAsync(
        string id,
        CancellationToken ct
    )
    {
        var versions = await Project(VersionsFor(id)).ToListAsync(ct);
        return versions
            .OrderBy(
                version => NuGetVersion.Parse(version.NormalizedVersion),
                VersionComparer.VersionRelease
            )
            .ToArray();
    }

    public Task<PackageVersionMetadata?> GetVersionAsync(
        PackageIdentity identity,
        CancellationToken ct
    ) =>
        Project(
                VersionsFor(identity.Id)
                    .Where(version =>
                        version.NormalizedVersion == identity.Version
                    )
            )
            .SingleOrDefaultAsync(ct);

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Where(version => version.Package.NormalizedId == normalizedId);
    }

    private static IQueryable<PackageVersionMetadata> Project(
        IQueryable<PackageVersion> versions
    ) =>
        versions.Select(version => new PackageVersionMetadata(
            version.Package.DisplayId,
            version.Package.NormalizedId,
            version.Version,
            version.NormalizedVersion,
            version.Authors,
            version.Description,
            version.Title,
            version.Tags,
            version.ProjectUrl,
            version.IsListed,
            version.PublishedAtUtc
        ));
}
