using Dpax.NuGet.Contracts;
using Dpax.NuGet.IO;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Results;
using Dpax.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Dpax.Features.Packages;

public class PackageService(
    ILogger<PackageService> logger,
    IStorageService storageService,
    IOptions<PackageOptions> options,
    DpaxDbContext database
) : IPackagePublishing
{
    public Task<bool> SetListingAsync(
        PackageIdentity identity,
        bool listed,
        CancellationToken ct
    )
    {
        string normalizedId = identity.Id.ToLowerInvariant();
        return SetListingAsync(
            database.PackageVersions.Where(version =>
                version.Package.NormalizedId == normalizedId
                && version.NormalizedVersion == identity.Version
            ),
            listed,
            ct
        );
    }

    public Task<bool> SetListingAsync(
        Guid packageId,
        Guid versionId,
        bool listed,
        CancellationToken ct
    ) =>
        SetListingAsync(
            database.PackageVersions.Where(version =>
                version.PackageId == packageId && version.Id == versionId
            ),
            listed,
            ct
        );

    private static async Task<bool> SetListingAsync(
        IQueryable<PackageVersion> versions,
        bool listed,
        CancellationToken ct
    )
    {
        int affected = await versions.ExecuteUpdateAsync(
            setters => setters.SetProperty(version => version.IsListed, listed),
            ct
        );
        return affected != 0;
    }

    public async Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(
        Stream packageStream,
        CancellationToken cancellationToken = default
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
            return new Failure<PublishError>(
                new PackageTooLarge(options.Value.MaxPackageBytes)
            );
        }

        try
        {
            Result<PackageMetadata, InvalidPackage> result;
            long packageSizeBytes;

            await using (
                var storedPackage = await storageService.GetObjectAsync(
                    temporaryObjectPath,
                    cancellationToken
                )
            )
            {
                if (storedPackage is null)
                    throw new FileNotFoundException(
                        "Temporary upload was not found."
                    );

                packageSizeBytes = storedPackage.Length;
                result = PackageReader.ReadMetadata(
                    storedPackage,
                    options.Value.MaxManifestBytes
                );
            }

            return result switch
            {
                Success<PackageMetadata> success =>
                    await PublishStoredPackageAsync(
                        temporaryObjectPath,
                        success.Value,
                        packageSizeBytes,
                        cancellationToken
                    ),
                Failure<InvalidPackage> failure => new Failure<PublishError>(
                    failure.Error
                ),
            };
        }
        finally
        {
            await TryDeleteObjectAsync(temporaryObjectPath);
        }
    }

    private async Task<
        Result<PackageIdentity, PublishError>
    > PublishStoredPackageAsync(
        string temporaryObjectPath,
        PackageMetadata metadata,
        long packageSizeBytes,
        CancellationToken cancellationToken
    )
    {
        var identity = metadata.Identity;
        var normalizedId = identity.Id.ToLowerInvariant();

        // SQLite's write transaction serializes publishers, including creation of the package ID.
        // Start after receiving/validating the upload so a slow request does not hold a database lock.
        await using var transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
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

        database.PackageVersions.Add(
            new PackageVersion
            {
                Package = package,
                Version = metadata.Version,
                NormalizedVersion = identity.Version,
                IsPrerelease = NuGetVersion
                    .Parse(identity.Version)
                    .IsPrerelease,
                Authors = metadata.Authors,
                Description = metadata.Description,
                Title = metadata.Title,
                Tags = metadata.Tags,
                ProjectUrl = metadata.ProjectUrl,
                PackageTypes = metadata.PackageTypes,
                PackageSizeBytes = packageSizeBytes,
            }
        );
        await database.SaveChangesAsync(cancellationToken);

        bool filePublished = false;
        try
        {
            await storageService.RenameObjectAsync(
                temporaryObjectPath,
                PackageStorage.GetPath(identity),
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
                await TryDeleteObjectAsync(PackageStorage.GetPath(identity));
            throw;
        }

        return new Success<PackageIdentity>(identity);
    }

    private async Task TryDeleteObjectAsync(string objectPath)
    {
        try
        {
            await storageService.DeleteObjectAsync(
                objectPath,
                CancellationToken.None
            );
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                ex,
                "Failed to remove upload {ObjectPath}",
                objectPath
            );
        }
    }
}
