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
        bool includeSemVer2,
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
        string? lower = null;
        string? upper = null;
        foreach (var version in sorted)
        {
            var leaf = await CreateLeafAsync(
                version,
                registrationBaseUrl,
                contentBaseUrl,
                includeSemVer2,
                ct
            );
            if (leaf is null)
                continue;

            leaves.Add(leaf);
            lower ??= version.NormalizedVersion;
            upper = version.NormalizedVersion;
        }

        if (lower is null)
            return null;

        var page = new RegistrationPageDto(
            registrationBaseUrl + id.ToLowerInvariant() + "/index.json#page",
            leaves.Count,
            lower,
            upper!,
            leaves
        );
        return new RegistrationIndexDto(1, [page]);
    }

    public async Task<RegistrationLeafDto?> GetLeafAsync(
        PackageIdentity identity,
        string registrationBaseUrl,
        string contentBaseUrl,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        var entry = await VersionsFor(identity.Id)
            .SingleOrDefaultAsync(version => version.NormalizedVersion == identity.Version, ct);
        return entry is null
            ? null
            : await CreateLeafAsync(entry, registrationBaseUrl, contentBaseUrl, includeSemVer2, ct);
    }

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Include(version => version.Package)
            .Where(version => version.Package.NormalizedId == normalizedId);
    }

    private async Task<RegistrationLeafDto?> CreateLeafAsync(
        PackageVersion version,
        string registrationBaseUrl,
        string contentBaseUrl,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        var packageVersion = NuGetVersion.Parse(version.Version);
        if (!includeSemVer2 && (version.RequiresSemVer2 == true || packageVersion.IsSemVer2))
            return null;

        string id = version.Package.NormalizedId;
        string normalizedVersion = version.NormalizedVersion;
        string registration = $"{registrationBaseUrl}{id}/";
        string leafUrl = registration + normalizedVersion + ".json";
        var identity = new PackageIdentity(id, normalizedVersion);
        await using var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
        var dependencies = stream is null
            ? []
            : PackageReader.ReadDependencyGroups(stream, options.Value.MaxManifestBytes);
        if (
            !includeSemVer2
            && version.RequiresSemVer2 is null
            && dependencies
                .SelectMany(group => group.Dependencies)
                .Any(dependency => PackageReader.RequiresSemVer2(dependency.Range))
        )
            return null;

        var catalogEntry = new CatalogEntryDto(
            leafUrl + "#catalogEntry",
            version.Package.DisplayId,
            packageVersion.ToFullString(),
            version.Authors,
            version.Description,
            version.Title,
            version.Tags,
            version.ProjectUrl,
            version.IsListed,
            version.PublishedAtUtc,
            dependencies,
            PackageAssetLinks.Resolve(version.IconLink, contentBaseUrl, id, normalizedVersion),
            PackageAssetLinks.Resolve(version.LicenseLink, contentBaseUrl, id, normalizedVersion),
            version.LicenseExpression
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
