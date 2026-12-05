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
    IOptions<PackageOptions> options,
    VulnerabilityFeed vulnerabilityFeed
)
{
    private const int PageSize = 64;

    public async Task<RegistrationIndexDto?> GetIndexAsync(
        string id,
        string registrationBaseUrl,
        string contentBaseUrl,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        var versions = await VisibleVersionsAsync(id, includeSemVer2, ct);
        if (versions.Length == 0)
            return null;

        bool inline = versions.Length < 2 * PageSize;
        var pages = new List<RegistrationPageDto>();
        foreach (var chunk in versions.Chunk(PageSize))
        {
            pages.Add(
                await CreatePageAsync(chunk, registrationBaseUrl, contentBaseUrl, inline, ct)
            );
        }

        return new RegistrationIndexDto(pages.Count, pages);
    }

    public async Task<RegistrationPageDto?> GetPageAsync(
        PackageIdentity lower,
        PackageIdentity upper,
        string registrationBaseUrl,
        string contentBaseUrl,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        var versions = await VisibleVersionsAsync(lower.Id, includeSemVer2, ct);
        int start = Array.FindIndex(versions, version =>
            version.NormalizedVersion == lower.Version
        );
        int end = Array.FindIndex(versions, version => version.NormalizedVersion == upper.Version);
        return start < 0 || end < start
            ? null
            : await CreatePageAsync(
                versions[start..(end + 1)],
                registrationBaseUrl,
                contentBaseUrl,
                inline: true,
                ct
            );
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
        return entry is null || !await IsVisibleAsync(entry, includeSemVer2, ct)
            ? null
            : await CreateLeafAsync(entry, registrationBaseUrl, contentBaseUrl, ct);
    }

    private async Task<PackageVersion[]> VisibleVersionsAsync(
        string id,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        var query = VersionsFor(id);
        if (!includeSemVer2)
            query = query.Where(version => version.RequiresSemVer2 != true);

        var versions = await query.ToListAsync(ct);
        var visible = new List<PackageVersion>(versions.Count);
        foreach (var version in versions)
        {
            if (await IsVisibleAsync(version, includeSemVer2, ct))
                visible.Add(version);
        }

        return visible
            .OrderBy(
                version => NuGetVersion.Parse(version.NormalizedVersion),
                VersionComparer.VersionRelease
            )
            .ToArray();
    }

    private async Task<bool> IsVisibleAsync(
        PackageVersion version,
        bool includeSemVer2,
        CancellationToken ct
    )
    {
        if (includeSemVer2)
            return true;
        if (version.RequiresSemVer2 is { } requiresSemVer2)
            return !requiresSemVer2;

        return !NuGetVersion.Parse(version.Version).IsSemVer2
            && !(await ReadDependencyGroupsAsync(version, ct))
                .SelectMany(group => group.Dependencies)
                .Any(dependency => PackageReader.RequiresSemVer2(dependency.Range));
    }

    private async Task<RegistrationPageDto> CreatePageAsync(
        PackageVersion[] versions,
        string registrationBaseUrl,
        string contentBaseUrl,
        bool inline,
        CancellationToken ct
    )
    {
        string registration = registrationBaseUrl + versions[0].Package.NormalizedId + "/";
        string lower = versions[0].NormalizedVersion;
        string upper = versions[^1].NormalizedVersion;
        List<RegistrationLeafDto>? leaves = null;
        if (inline)
        {
            leaves = new List<RegistrationLeafDto>(versions.Length);
            foreach (var version in versions)
                leaves.Add(await CreateLeafAsync(version, registrationBaseUrl, contentBaseUrl, ct));
        }

        return new RegistrationPageDto(
            $"{registration}page/{lower}/{upper}.json",
            versions.Length,
            lower,
            upper,
            leaves,
            inline ? registration + "index.json" : null
        );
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
        var packageVersion = NuGetVersion.Parse(version.Version);

        string id = version.Package.NormalizedId;
        string normalizedVersion = version.NormalizedVersion;
        string registration = $"{registrationBaseUrl}{id}/";
        string leafUrl = registration + normalizedVersion + ".json";
        var dependencies = await ReadDependencyGroupsAsync(version, ct);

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
            version.LicenseExpression,
            vulnerabilityFeed
                .ForVersion(id, packageVersion)
                .Select(entry => new RegistrationVulnerabilityDto(
                    entry.AdvisoryUrl,
                    entry.Severity
                ))
                .ToArray()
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

    private async Task<IReadOnlyList<RegistrationDependencyGroupDto>> ReadDependencyGroupsAsync(
        PackageVersion version,
        CancellationToken ct
    )
    {
        var identity = new PackageIdentity(version.Package.NormalizedId, version.NormalizedVersion);
        await using var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
        return stream is null
            ? []
            : PackageReader.ReadDependencyGroups(stream, options.Value.MaxManifestBytes);
    }
}
