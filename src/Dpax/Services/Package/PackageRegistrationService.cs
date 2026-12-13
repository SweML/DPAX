using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public sealed class PackageRegistrationService(DpaxDbContext database)
{
    public async Task<RegistrationIndexDto?> GetIndexAsync(
        string id,
        string registrationBaseUrl,
        string contentBaseUrl,
        CancellationToken ct
    )
    {
        var versions = await VersionsFor(id).ToListAsync(ct);
        if (versions.Count == 0)
            return null;

        var sorted = versions
            .OrderBy(
                version =>
                    NuGetVersion.Parse(version.NormalizedVersion),
                VersionComparer.VersionRelease
            )
            .ToArray();
        var page = new RegistrationPageDto(
            registrationBaseUrl
                + id.ToLowerInvariant()
                + "/index.json#page",
            sorted.Length,
            sorted[0].NormalizedVersion,
            sorted[^1].NormalizedVersion,
            [
                .. sorted.Select(version =>
                    CreateLeaf(
                        version,
                        registrationBaseUrl,
                        contentBaseUrl
                    )
                ),
            ]
        );
        return new RegistrationIndexDto(1, [page]);
    }

    public async Task<RegistrationLeafDto?> GetLeafAsync(
        PackageIdentity identity,
        string registrationBaseUrl,
        string contentBaseUrl,
        CancellationToken ct
    )
    {
        var entry = await VersionsFor(identity.Id)
            .SingleOrDefaultAsync(
                version =>
                    version.NormalizedVersion == identity.Version,
                ct
            );
        return entry is null
            ? null
            : CreateLeaf(entry, registrationBaseUrl, contentBaseUrl);
    }

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Include(version => version.Package)
            .Where(version =>
                version.Package.NormalizedId == normalizedId
            );
    }

    private static RegistrationLeafDto CreateLeaf(
        PackageVersion version,
        string registrationBaseUrl,
        string contentBaseUrl
    )
    {
        string id = version.Package.NormalizedId;
        string normalizedVersion = version.NormalizedVersion;
        string registration = $"{registrationBaseUrl}{id}/";
        string leafUrl = registration + normalizedVersion + ".json";
        var catalogEntry = new CatalogEntryDto(
            leafUrl + "#catalogEntry",
            version.Package.DisplayId,
            NuGetVersion.Parse(version.Version).ToFullString(),
            version.Authors,
            version.Description,
            version.Title,
            version.Tags,
            version.ProjectUrl,
            version.IsListed,
            version.PublishedAtUtc
        );
        return new RegistrationLeafDto(
            leafUrl,
            version.IsListed,
            version.PublishedAtUtc,
            registration + "index.json",
            $"{contentBaseUrl}{id}/{normalizedVersion}/{id}.{normalizedVersion}.nupkg",
            catalogEntry
        );
    }
}
