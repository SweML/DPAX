using Dpax.NuGet.Contracts;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Features.Packages;

public sealed class PackageContentService(
    DpaxDbContext database,
    IStorageService storage,
    IOptions<PackageOptions> options
) : IPackageContent
{
    public async Task<IReadOnlyList<string>?> GetVersionsAsync(
        string id,
        CancellationToken ct
    )
    {
        var versions = await VersionsFor(id)
            .Select(version => version.NormalizedVersion)
            .ToListAsync(ct);
        return versions.Count == 0
            ? null
            : versions
                .OrderBy(NuGetVersion.Parse, VersionComparer.VersionRelease)
                .ToArray();
    }

    public async Task<byte[]?> GetManifestAsync(
        PackageIdentity identity,
        CancellationToken ct
    )
    {
        if (await FindVersionIdAsync(identity, ct) is null)
            return null;

        await using var stream = await storage.GetObjectAsync(
            PackageStorage.GetPath(identity),
            ct
        );
        return stream is null
            ? null
            : await PackageReader.ReadManifestBytesAsync(
                stream,
                options.Value.MaxManifestBytes,
                ct
            );
    }

    // The caller owns the returned stream.
    public async Task<Stream?> OpenPackageAsync(
        PackageIdentity identity,
        bool countDownload,
        CancellationToken ct
    )
    {
        var versionId = await FindVersionIdAsync(identity, ct);
        if (versionId is null)
            return null;

        var stream = await storage.GetObjectAsync(
            PackageStorage.GetPath(identity),
            ct
        );
        if (stream is null || !countDownload)
            return stream;

        try
        {
            await database
                .PackageVersions.Where(entry => entry.Id == versionId.Value)
                .ExecuteUpdateAsync(
                    setters =>
                        setters.SetProperty(
                            entry => entry.DownloadCount,
                            entry => entry.DownloadCount + 1
                        ),
                    ct
                );
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Where(version => version.Package.NormalizedId == normalizedId);
    }

    private Task<Guid?> FindVersionIdAsync(
        PackageIdentity identity,
        CancellationToken ct
    ) =>
        VersionsFor(identity.Id)
            .Where(version => version.NormalizedVersion == identity.Version)
            .Select(version => (Guid?)version.Id)
            .SingleOrDefaultAsync(ct);
}
