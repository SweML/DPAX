using Dpax.Configuration;
using Dpax.Features.ApiKeys;
using Dpax.Features.Packages;
using Dpax.Features.Users;
using Dpax.NuGet;
using Dpax.NuGet.Contracts;
using Dpax.Persistence;
using Dpax.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dpax.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDpax(this IServiceCollection services)
    {
        services.AddDbContext<DpaxDbContext>(
            (provider, options) =>
            {
                var configuration =
                    provider.GetRequiredService<IConfiguration>();
                var connectionString = configuration.GetConnectionString("Dpax")
                    ?? throw new InvalidOperationException(
                        "Connection string 'Dpax' is required."
                    );
                options.UseSqlite(connectionString);
            }
        );

        services
            .AddIdentityApiEndpoints<IdentityUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<DpaxDbContext>();
        services.ConfigureApplicationCookie(options =>
            options.Cookie.Path = "/"
        );
        services.AddAuthorization();
        services.AddScoped<UserAdministration>();

        services
            .AddOptions<PackageOptions>()
            .BindConfiguration(PackageOptions.SectionName)
            .Validate(
                options =>
                    options.MaxPackageBytes > 0
                    && options.MaxPackageBytes
                        < long.MaxValue - PackageOptions.MultipartOverheadBytes,
                "Package size limit must be positive and leave room for multipart overhead."
            )
            .Validate(
                options =>
                    options.MaxManifestBytes > 0
                    && options.MaxManifestBytes < long.MaxValue,
                "Manifest size limit must be positive."
            )
            .Validate(
                options => options.MaxBoundaryLength is > 0 and <= 1024,
                "Multipart boundary limit must be between 1 and 1024 characters."
            )
            .ValidateOnStart();

        services
            .AddOptions<StorageOptions>()
            .BindConfiguration(StorageOptions.SectionName)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.RootPath),
                "Storage root path is required."
            )
            .ValidateOnStart();

        services.AddSingleton<IdentificationMiddleware>();
        services.AddNuGetProtocol();
        services.AddSingleton<IStorageService>(provider =>
        {
            var options = provider
                .GetRequiredService<IOptions<StorageOptions>>()
                .Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var storageRoot = Path.GetFullPath(
                options.RootPath,
                environment.ContentRootPath
            );
            return new FileSystemStorageService(
                provider.GetRequiredService<
                    ILogger<FileSystemStorageService>
                >(),
                storageRoot
            );
        });
        services
            .AddOptions<PublishingOptions>()
            .BindConfiguration(PublishingOptions.SectionName);
        services.AddSingleton<PackageWriteAuthorizer>();
        services.AddScoped<PackageService>();
        services.AddScoped<IPackagePublishing>(provider =>
            provider.GetRequiredService<PackageService>()
        );
        services.AddScoped<IPackageMetadata, PackageRegistrationService>();
        services.AddScoped<IPackageContent, PackageContentService>();
        services.AddScoped<IPackageSearch, SearchService>();

        return services;
    }
}
