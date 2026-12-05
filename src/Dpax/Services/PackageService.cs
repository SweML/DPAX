using Dpax.Results;
using Dpax.Services.Package;

namespace Dpax.Services;

public class PackageService(ILogger<PackageService> logger, IStorageService storageService)
{
    private readonly HashSet<string> _packages = [];
    private readonly Lock _packagesLock = new();

    public async Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(Stream file, CancellationToken ct)
    {
        var tempName = Guid.NewGuid() + ".tmp";

        await storageService.StoreObjectAsync(tempName, file, ct);

        try
        {
            Result<PackageIdentity, InvalidPackage> result;

            await using (var storedPackage = await storageService.GetObjectAsync(tempName, ct))
            {
                if (storedPackage is null)
                    throw new FileNotFoundException("Temporary upload was not found.");

                result = PackageReader.ReadIdentity(storedPackage);
            }

            return result switch
            {
                Success<PackageIdentity> success => await PublishStoredPackage(tempName, success.Value, ct),
                Failure<InvalidPackage> failure => new Failure<PublishError>(failure.Error),
            };
        }
        finally
        {
            try
            {
                await storageService.DeleteObjectAsync(tempName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Failed to remove temporary upload {TempName}", tempName);
            }
        }
    }

    private async Task<Result<PackageIdentity, PublishError>> PublishStoredPackage(
        string temporaryObjectPath, PackageIdentity identity, CancellationToken ct)
    {
        var packageName = $"{identity.Id}-{identity.Version}";
        try
        {
            await storageService.RenameObjectAsync(temporaryObjectPath, packageName + ".nupkg", ct);
        }
        catch (ObjectAlreadyExistsException)
        {
            return new Failure<PublishError>(new PackageAlreadyExists(identity.Id, identity.Version));
        }

        lock (_packagesLock)
        {
            _packages.Add(packageName);
        }

        return new Success<PackageIdentity>(identity);
    }
}
