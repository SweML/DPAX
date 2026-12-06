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
        await using var stream = await OpenArchiveAsync(identity, identity.StoragePath, ct);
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
        await using var stream = await OpenArchiveAsync(identity, identity.StoragePath, ct);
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
    public Task<Stream?> OpenSymbolsAsync(PackageIdentity identity, CancellationToken ct) =>
        OpenArchiveAsync(identity, identity.SymbolsStoragePath, ct);

    internal async Task<PackageDownload?> OpenPackageDownloadAsync(
        PackageIdentity identity,
        CancellationToken ct
    )
    {
        var version = await FindVersion(identity)
            .Select(entry => new
            {
                entry.Id,
                entry.PublishedAtUtc,
                entry.PackageSha512,
            })
            .SingleOrDefaultAsync(ct);
        if (version is null)
            return null;

        var stream = await storage.GetObjectAsync(identity.StoragePath, ct);
        return stream is null
            ? null
            : new PackageDownload(
                version.Id,
                version.PublishedAtUtc,
                version.PackageSha512,
                stream
            );
    }

    internal Task CountDownloadAsync(Guid versionId, CancellationToken ct) =>
        database
            .PackageVersions.Where(entry => entry.Id == versionId)
            .ExecuteUpdateAsync(
                setters =>
                    setters.SetProperty(
                        entry => entry.DownloadCount,
                        entry => entry.DownloadCount + 1
                    ),
                ct
            );

    private async Task<Stream?> OpenArchiveAsync(
        PackageIdentity identity,
        string path,
        CancellationToken ct
    ) => await FindVersion(identity).AnyAsync(ct) ? await storage.GetObjectAsync(path, ct) : null;

    private IQueryable<PackageVersion> VersionsFor(string id)
    {
        string normalizedId = id.ToLowerInvariant();
        return database
            .PackageVersions.AsNoTracking()
            .Where(version => version.Package.NormalizedId == normalizedId);
    }

    private IQueryable<PackageVersion> FindVersion(PackageIdentity identity) =>
        VersionsFor(identity.Id).Where(version => version.NormalizedVersion == identity.Version);

    internal sealed record PackageDownload(
        Guid VersionId,
        DateTimeOffset PublishedAt,
        string? Sha512,
        Stream Stream
    );
}
