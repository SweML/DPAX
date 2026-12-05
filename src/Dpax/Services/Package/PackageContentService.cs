using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public sealed class PackageContentService(
    DpaxDbContext database,
    IStorageService storage,
    IOptions<PackageOptions> options
)
{
    public async Task<PackageVersionsDto?> GetVersionsAsync(string id, CancellationToken ct)
    {
        var versions = await VersionsFor(id)
            .Select(version => version.NormalizedVersion)
            .ToListAsync(ct);
        return versions.Count == 0
            ? null
            : new PackageVersionsDto(
                versions.OrderBy(NuGetVersion.Parse, VersionComparer.VersionRelease).ToArray()
            );
    }

    public async Task<byte[]?> GetManifestAsync(PackageIdentity identity, CancellationToken ct)
    {
        if (await FindVersionIdAsync(identity, ct) is null)
            return null;

        await using var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
        return stream is null
            ? null
            : await PackageReader.ReadManifestBytesAsync(
                stream,
                options.Value.MaxManifestBytes,
                ct
            );
    }

    public async Task<byte[]?> GetEmbeddedFileAsync(
        PackageIdentity identity,
        string elementName,
        CancellationToken ct
    )
    {
        await using var stream = await OpenPackageAsync(identity, countDownload: false, ct);
        return stream is null
            ? null
            : await PackageReader.ReadEmbeddedFileAsync(
                stream,
                options.Value.MaxManifestBytes,
                elementName,
                ct
            );
    }

    // The caller owns the returned stream.
    public async Task<Stream?> OpenSymbolsAsync(PackageIdentity identity, CancellationToken ct) =>
        await FindVersionIdAsync(identity, ct) is null
            ? null
            : await storage.GetObjectAsync(identity.SymbolsStoragePath, ct);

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

        var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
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

    private Task<Guid?> FindVersionIdAsync(PackageIdentity identity, CancellationToken ct) =>
        VersionsFor(identity.Id)
            .Where(version => version.NormalizedVersion == identity.Version)
            .Select(version => (Guid?)version.Id)
            .SingleOrDefaultAsync(ct);
}
