using Dpax.Configuration;
using Dpax.Persistence;
using Dpax.Services;
using Dpax.Services.Package;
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
                var configuration = provider.GetRequiredService<IConfiguration>();
                var connectionString = configuration.GetConnectionString("Dpax")
                    ?? throw new InvalidOperationException("Connection string 'Dpax' is required.");
                options.UseSqlite(connectionString);
            }
        );

        services.AddIdentityApiEndpoints<IdentityUser>().AddEntityFrameworkStores<DpaxDbContext>();
        services.ConfigureApplicationCookie(options => options.Cookie.Path = "/");
        services.AddAuthorization();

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
                options => options.MaxManifestBytes > 0 && options.MaxManifestBytes < long.MaxValue,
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
        services
            .AddOptions<FeedLinkOptions>()
            .BindConfiguration(FeedLinkOptions.SectionName)
            .Validate(
                options => IsWebLink(options.PackageDetails, requireHttps: true),
                "FeedLinks:PackageDetails must be an absolute HTTPS URL."
            )
            .Validate(
                options => IsWebLink(options.ReportAbuse, requireHttps: false),
                "FeedLinks:ReportAbuse must be an absolute HTTP or HTTPS URL."
            )
            .Validate(
                options =>
                    string.IsNullOrWhiteSpace(options.OwnerDetails)
                    || (
                        !string.IsNullOrWhiteSpace(options.Owner)
                        && IsWebLink(options.OwnerDetails, requireHttps: true)
                        && options.OwnerDetails.Contains("{owner}", StringComparison.Ordinal)
                    ),
                "FeedLinks:OwnerDetails requires FeedLinks:Owner and an absolute HTTPS URL with an {owner} placeholder."
            )
            .ValidateOnStart();
        services.AddSingleton<ServiceIndexService>();
        services.AddSingleton<VulnerabilityFeed>();
        services.AddSingleton<RepositoryCertificates>();
        services.AddSingleton<IStorageService>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<StorageOptions>>().Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var storageRoot = Path.GetFullPath(options.RootPath, environment.ContentRootPath);
            return new FileSystemStorageService(
                provider.GetRequiredService<ILogger<FileSystemStorageService>>(),
                storageRoot
            );
        });
        services.AddOptions<PublishingOptions>().BindConfiguration(PublishingOptions.SectionName);
        services.AddSingleton<PackageWriteAuthorizer>();
        services.AddScoped<PackageService>();
        services.AddScoped<PackageRegistrationService>();
        services.AddScoped<PackageContentService>();
        services.AddScoped<SearchService>();

        return services;
    }

    private static bool IsWebLink(string? value, bool requireHttps) =>
        string.IsNullOrWhiteSpace(value)
        || (
            Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && (
                uri.Scheme == Uri.UriSchemeHttps
                || (!requireHttps && uri.Scheme == Uri.UriSchemeHttp)
            )
        );
}
