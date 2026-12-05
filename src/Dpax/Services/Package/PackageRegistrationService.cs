using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public sealed class PackageRegistrationService(
    DpaxDbContext database,
    IStorageService storage,
    IOptions<PackageOptions> options
)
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
                version => NuGetVersion.Parse(version.NormalizedVersion),
                VersionComparer.VersionRelease
            )
            .ToArray();
        var leaves = new List<RegistrationLeafDto>(sorted.Length);
        foreach (var version in sorted)
        {
            leaves.Add(await CreateLeafAsync(version, registrationBaseUrl, contentBaseUrl, ct));
        }

        var page = new RegistrationPageDto(
            registrationBaseUrl + id.ToLowerInvariant() + "/index.json#page",
            sorted.Length,
            sorted[0].NormalizedVersion,
            sorted[^1].NormalizedVersion,
            leaves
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
            .SingleOrDefaultAsync(version => version.NormalizedVersion == identity.Version, ct);
        return entry is null
            ? null
            : await CreateLeafAsync(entry, registrationBaseUrl, contentBaseUrl, ct);
    }

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Include(version => version.Package)
            .Where(version => version.Package.NormalizedId == normalizedId);
    }

    private async Task<RegistrationLeafDto> CreateLeafAsync(
        PackageVersion version,
        string registrationBaseUrl,
        string contentBaseUrl,
        CancellationToken ct
    )
    {
        string id = version.Package.NormalizedId;
        string normalizedVersion = version.NormalizedVersion;
        string registration = $"{registrationBaseUrl}{id}/";
        string leafUrl = registration + normalizedVersion + ".json";
        var identity = new PackageIdentity(id, normalizedVersion);
        await using var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
        var dependencies = stream is null
            ? []
            : PackageReader.ReadDependencyGroups(stream, options.Value.MaxManifestBytes);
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
            version.PublishedAtUtc,
            dependencies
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
