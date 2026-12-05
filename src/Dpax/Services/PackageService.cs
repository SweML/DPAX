using Dpax.Configuration;
using Dpax.IO;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.Extensions.Options;

namespace Dpax.Services;

public class PackageService(
    ILogger<PackageService> logger,
    IStorageService storageService,
    IOptions<PackageOptions> options)
{
    public async Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(
        Stream packageStream, CancellationToken cancellationToken = default)
    {
        var temporaryObjectPath = $"uploads/{Guid.NewGuid():N}.tmp";

        using var limitedPackage = new LimitedReadStream(packageStream, options.Value.MaxPackageBytes);
        try
        {
            await storageService.StoreObjectAsync(temporaryObjectPath, limitedPackage, cancellationToken);
        }
        catch (ReadLimitExceededException)
        {
            return new Failure<PublishError>(new PackageTooLarge(options.Value.MaxPackageBytes));
        }

        try
        {
            Result<PackageIdentity, InvalidPackage> result;

            await using (var storedPackage = await storageService.GetObjectAsync(temporaryObjectPath, cancellationToken))
            {
                if (storedPackage is null)
                    throw new FileNotFoundException("Temporary upload was not found.");

                result = PackageReader.ReadIdentity(storedPackage, options.Value.MaxManifestBytes);
            }

            return result switch
            {
                Success<PackageIdentity> success => await PublishStoredPackageAsync(temporaryObjectPath, success.Value, cancellationToken),
                Failure<InvalidPackage> failure => new Failure<PublishError>(failure.Error),
            };
        }
        finally
        {
            try
            {
                await storageService.DeleteObjectAsync(temporaryObjectPath, CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Failed to remove temporary upload {ObjectPath}", temporaryObjectPath);
            }
        }
    }

    private async Task<Result<PackageIdentity, PublishError>> PublishStoredPackageAsync(
        string temporaryObjectPath, PackageIdentity identity, CancellationToken cancellationToken)
    {
        try
        {
            await storageService.RenameObjectAsync(temporaryObjectPath, identity.StoragePath, cancellationToken);
        }
        catch (ObjectAlreadyExistsException)
        {
            return new Failure<PublishError>(new PackageAlreadyExists(identity.Id, identity.Version));
        }

        return new Success<PackageIdentity>(identity);
    }
}
