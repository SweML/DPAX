using Dpax.Services.Package;

namespace Dpax.Services;

public class PackageService(ILogger<PackageService> logger, IStorageService storageService)
{
    private readonly HashSet<string> _packages = [];
    private readonly Lock _packagesLock = new();

    public async Task UploadPackage(Stream file, CancellationToken ct)
    {
        var tempName = Guid.NewGuid() + ".tmp";

        await storageService.StoreObject(tempName, file, ct);

        try
        {
            string packageName;

            await using (var storedPackage = await storageService.GetObject(tempName, ct))
            {
                if (storedPackage is null)
                    throw new FileNotFoundException("Temporary upload was not found.");

                var (id, version) = PackageReader.ReadIdentity(storedPackage);
                packageName = $"{id}-{version}";
            }

            await storageService.RenameObject(tempName, packageName + ".nupkg", ct);

            lock (_packagesLock)
            {
                _packages.Add(packageName);
            }
        }
        finally
        {
            try
            {
                await storageService.DeleteObject(tempName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Failed to remove temporary upload {TempName}", tempName);
            }
        }
    }
}
