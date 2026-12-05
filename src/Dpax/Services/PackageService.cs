using System.Security.Cryptography;
using Dpax.Configuration;
using Dpax.IO;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Services;

public class PackageService(
    ILogger<PackageService> logger,
    IStorageService storageService,
    IOptions<PackageOptions> options,
    DpaxDbContext database
)
{
    public async Task BackfillPackageMetadataAsync(CancellationToken ct)
    {
        var legacyVersions = await database
            .PackageVersions.Where(version =>
                version.PackageTypes == null
                || version.RequiresSemVer2 == null
                || !version.AssetLinksIndexed
            )
            .Select(version => new
            {
                version.Id,
                version.Package.NormalizedId,
                version.NormalizedVersion,
            })
            .ToListAsync(ct);

        foreach (var version in legacyVersions)
        {
            var identity = new PackageIdentity(version.NormalizedId, version.NormalizedVersion);
            await using var stream = await storageService.GetObjectAsync(identity.StoragePath, ct);
            if (
                stream is null
                || PackageReader.ReadMetadata(stream, options.Value.MaxManifestBytes)
                    is not Success<PackageMetadata> metadata
            )
            {
                logger.LogWarning(
                    "Could not backfill metadata from {PackageId} {Version}.",
                    identity.Id,
                    identity.Version
                );
                continue;
            }

            var packageTypes = metadata.Value.PackageTypes;
            bool requiresSemVer2 = metadata.Value.RequiresSemVer2;
            var assets = metadata.Value.Assets;
            await database
                .PackageVersions.Where(entry =>
                    entry.Id == version.Id
                    && (
                        entry.PackageTypes == null
                        || entry.RequiresSemVer2 == null
                        || !entry.AssetLinksIndexed
                    )
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(entry => entry.PackageTypes, packageTypes)
                            .SetProperty(entry => entry.RequiresSemVer2, requiresSemVer2)
                            .SetProperty(entry => entry.IconLink, assets.Icon)
                            .SetProperty(entry => entry.LicenseLink, assets.License)
                            .SetProperty(entry => entry.LicenseExpression, assets.LicenseExpression)
                            .SetProperty(entry => entry.AssetLinksIndexed, true),
                    ct
                );
        }
    }

    public async Task<bool> SetListingAsync(
        PackageIdentity identity,
        bool listed,
        CancellationToken ct
    )
    {
        string normalizedId = identity.Id.ToLowerInvariant();
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        var version = await database.PackageVersions.SingleOrDefaultAsync(
            version =>
                version.Package.NormalizedId == normalizedId
                && version.NormalizedVersion == identity.Version,
            ct
        );
        if (version is null)
            return false;
        if (version.IsListed == listed)
            return true;

        version.IsListed = listed;
        DateTimeOffset published = listed
            ? DateTimeOffset.UtcNow
            : new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await AppendCatalogEventAsync(version, published, ct);
        await database.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(
        Stream packageStream,
        CancellationToken cancellationToken = default
    ) => UploadAsync(packageStream, symbols: false, cancellationToken);

    public Task<Result<PackageIdentity, PublishError>> UploadSymbolsAsync(
        Stream packageStream,
        CancellationToken cancellationToken
    ) => UploadAsync(packageStream, symbols: true, cancellationToken);

    private async Task<Result<PackageIdentity, PublishError>> UploadAsync(
        Stream packageStream,
        bool symbols,
        CancellationToken cancellationToken
    )
    {
        var temporaryObjectPath = $"uploads/{Guid.NewGuid():N}.tmp";

        using var limitedPackage = new LimitedReadStream(
            packageStream,
            options.Value.MaxPackageBytes
        );
        try
        {
            await storageService.StoreObjectAsync(
                temporaryObjectPath,
                limitedPackage,
                cancellationToken
            );
        }
        catch (ReadLimitExceededException)
        {
            return new Failure<PublishError>(new PackageTooLarge(options.Value.MaxPackageBytes));
        }

        try
        {
            Result<PackageMetadata, InvalidPackage> result;
            long packageSizeBytes;
            string? packageSha512 = null;

            await using (
                var storedPackage = await storageService.GetObjectAsync(
                    temporaryObjectPath,
                    cancellationToken
                )
            )
            {
                if (storedPackage is null)
                    throw new FileNotFoundException("Temporary upload was not found.");

                packageSizeBytes = storedPackage.Length;
                result = PackageReader.ReadMetadata(
                    storedPackage,
                    options.Value.MaxManifestBytes,
                    symbols
                );
                if (!symbols && result is Success<PackageMetadata>)
                {
                    storedPackage.Position = 0;
                    packageSha512 = Convert.ToBase64String(
                        await SHA512.HashDataAsync(storedPackage, cancellationToken)
                    );
                }
            }

            return result switch
            {
                Success<PackageMetadata> success when symbols => await PublishStoredSymbolsAsync(
                    temporaryObjectPath,
                    success.Value.Identity,
                    cancellationToken
                ),
                Success<PackageMetadata> success => await PublishStoredPackageAsync(
                    temporaryObjectPath,
                    success.Value,
                    packageSizeBytes,
                    packageSha512!,
                    cancellationToken
                ),
                Failure<InvalidPackage> failure => new Failure<PublishError>(failure.Error),
            };
        }
        finally
        {
            await TryDeleteObjectAsync(temporaryObjectPath);
        }
    }

    private async Task<Result<PackageIdentity, PublishError>> PublishStoredSymbolsAsync(
        string temporaryObjectPath,
        PackageIdentity identity,
        CancellationToken ct
    )
    {
        string normalizedId = identity.Id.ToLowerInvariant();
        bool exists = await database.PackageVersions.AnyAsync(
            version =>
                version.Package.NormalizedId == normalizedId
                && version.NormalizedVersion == identity.Version,
            ct
        );
        if (!exists)
            return new Failure<PublishError>(new PackageNotFound(identity.Id, identity.Version));

        await storageService.ReplaceObjectAsync(
            temporaryObjectPath,
            identity.SymbolsStoragePath,
            ct
        );
        return new Success<PackageIdentity>(identity);
    }

    private async Task<Result<PackageIdentity, PublishError>> PublishStoredPackageAsync(
        string temporaryObjectPath,
        PackageMetadata metadata,
        long packageSizeBytes,
        string packageSha512,
        CancellationToken cancellationToken
    )
    {
        var identity = metadata.Identity;
        var normalizedId = identity.Id.ToLowerInvariant();

        // SQLite's write transaction serializes publishers, including creation of the package ID.
        // Start after receiving/validating the upload so a slow request does not hold a database lock.
        await using var transaction = await database.Database.BeginTransactionAsync(
            cancellationToken
        );
        var package = await database.Packages.SingleOrDefaultAsync(
            package => package.NormalizedId == normalizedId,
            cancellationToken
        );
        if (
            package is not null
            && await database.PackageVersions.AnyAsync(
                version =>
                    version.PackageId == package.Id
                    && version.NormalizedVersion == identity.Version,
                cancellationToken
            )
        )
        {
            return new Failure<PublishError>(
                new PackageAlreadyExists(identity.Id, identity.Version)
            );
        }

        package ??= new Persistence.Entities.Package
        {
            NormalizedId = normalizedId,
            DisplayId = identity.Id,
        };

        var version = new PackageVersion
        {
            Package = package,
            Version = metadata.Version,
            NormalizedVersion = identity.Version,
            IsPrerelease = NuGetVersion.Parse(identity.Version).IsPrerelease,
            RequiresSemVer2 = metadata.RequiresSemVer2,
            Authors = metadata.Authors,
            Description = metadata.Description,
            Title = metadata.Title,
            Tags = metadata.Tags,
            ProjectUrl = metadata.ProjectUrl,
            IconLink = metadata.Assets.Icon,
            LicenseLink = metadata.Assets.License,
            LicenseExpression = metadata.Assets.LicenseExpression,
            AssetLinksIndexed = true,
            PackageTypes = metadata.PackageTypes,
            PackageSizeBytes = packageSizeBytes,
            PackageSha512 = packageSha512,
        };
        database.PackageVersions.Add(version);
        await AppendCatalogEventAsync(version, version.PublishedAtUtc, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);

        bool filePublished = false;
        try
        {
            await storageService.RenameObjectAsync(
                temporaryObjectPath,
                identity.StoragePath,
                cancellationToken
            );
            filePublished = true;
            await transaction.CommitAsync(cancellationToken);
        }
        catch (ObjectAlreadyExistsException)
        {
            return new Failure<PublishError>(
                new PackageAlreadyExists(identity.Id, identity.Version)
            );
        }
        catch
        {
            // Keep the write lock until cleanup finishes so a retry cannot adopt this file.
            if (filePublished)
                await TryDeleteObjectAsync(identity.StoragePath);
            throw;
        }

        return new Success<PackageIdentity>(identity);
    }

    private async Task AppendCatalogEventAsync(
        PackageVersion version,
        DateTimeOffset published,
        CancellationToken ct
    )
    {
        // The SQLite write transaction serializes catalog commits with package updates.
        var previous = await database
            .CatalogEvents.OrderByDescending(entry => entry.Sequence)
            .Select(entry => new { entry.Sequence, entry.CommittedAtUtcTicks })
            .FirstOrDefaultAsync(ct);
        database.CatalogEvents.Add(
            new CatalogEvent
            {
                PackageVersionId = version.Id,
                Sequence = (previous?.Sequence ?? 0) + 1,
                CommittedAtUtcTicks = Math.Max(
                    DateTimeOffset.UtcNow.UtcTicks,
                    (previous?.CommittedAtUtcTicks ?? 0) + 1
                ),
                PublishedAtUtcTicks = published.UtcTicks,
                Listed = version.IsListed,
            }
        );
    }

    private async Task TryDeleteObjectAsync(string objectPath)
    {
        try
        {
            await storageService.DeleteObjectAsync(objectPath, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to remove upload {ObjectPath}", objectPath);
        }
    }
}
