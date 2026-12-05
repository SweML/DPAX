using Dpax.Configuration;
using Dpax.Services;
using Microsoft.Extensions.Options;

namespace Dpax.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDpax(this IServiceCollection services)
    {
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
