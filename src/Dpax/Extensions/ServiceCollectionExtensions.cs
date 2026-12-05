using Dpax.Configuration;
using Dpax.Services;
using Microsoft.Extensions.Options;

namespace Dpax.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDpax(this IServiceCollection services)
    {
        services.AddOptions<PackageOptions>()
            .BindConfiguration(PackageOptions.SectionName)
            .Validate(options => options.MaxPackageBytes > 0
                && options.MaxPackageBytes < long.MaxValue - PackageOptions.MultipartOverheadBytes,
                "Package size limit must be positive and leave room for multipart overhead.")
            .Validate(options => options.MaxManifestBytes > 0 && options.MaxManifestBytes < long.MaxValue,
                "Manifest size limit must be positive.")
            .Validate(options => options.MaxBoundaryLength is > 0 and <= 1024,
                "Multipart boundary limit must be between 1 and 1024 characters.")
            .ValidateOnStart();

        services.AddOptions<StorageOptions>()
            .BindConfiguration(StorageOptions.SectionName)
            .Validate(options => !string.IsNullOrWhiteSpace(options.RootPath), "Storage root path is required.")
            .ValidateOnStart();

        services.AddSingleton<IdentificationMiddleware>();
        services.AddSingleton<ServiceIndexService>();
        services.AddSingleton<IStorageService>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<StorageOptions>>().Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var storageRoot = Path.GetFullPath(options.RootPath, environment.ContentRootPath);
            return new FileSystemStorageService(
                provider.GetRequiredService<ILogger<FileSystemStorageService>>(), storageRoot);
        });
        services.AddSingleton<PackageService>();

        return services;
    }
}
