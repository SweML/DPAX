using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Dpax.Endpoints;

internal static class PackageReadEndpoints
{
    private const string RegistrationRoute = "/registration";
    internal const string RegistrationPath = "/v3" + RegistrationRoute + "/";
    internal const string ContentPath = "/v3/flatcontainer/";
    private const string ReadmeTemplate = "/flatcontainer/{lower_id}/{lower_version}/readme";
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    internal static void Map(RouteGroupBuilder group)
    {
        MapRegistration(
                group,
                RegistrationRoute,
                includeSemVer2: true,
                "RegistrationsBaseUrl/3.6.0"
            )
            .WithResponseCompression();
        MapRegistration(
                group,
                "/registration-gz",
                includeSemVer2: false,
                "RegistrationsBaseUrl/3.4.0"
            )
            .WithResponseCompression();
        MapRegistration(
            group,
            "/registration-legacy",
            includeSemVer2: false,
            "RegistrationsBaseUrl",
            "RegistrationsBaseUrl/3.0.0-beta",
            "RegistrationsBaseUrl/3.0.0-rc"
        );

        var content = group
            .MapGroup("/flatcontainer")
            .WithMetadata(new NuGetResourceMetadata("PackageBaseAddress/3.0.0", ContentPath));
        content.MapMethods("/{id}/index.json", ReadMethods, Versions);
        content.MapMethods("/{id}/{version}/{fileName}", ReadMethods, Download);
        group
            .MapMethods(ReadmeTemplate, ReadMethods, Readme)
            .WithMetadata(
                new NuGetResourceMetadata("ReadmeUriTemplate/6.13.0", "/v3" + ReadmeTemplate)
            );
    }

    private static RouteGroupBuilder MapRegistration(
        RouteGroupBuilder group,
        string route,
        bool includeSemVer2,
        params string[] resourceTypes
    )
    {
        string path = "/v3" + route + "/";
        var registration = group
            .MapGroup(route)
            .WithMetadata(new RegistrationHive(path, includeSemVer2));
        foreach (string resourceType in resourceTypes)
            registration.WithMetadata(new NuGetResourceMetadata(resourceType, path));

        registration.MapMethods("/{id}/index.json", ReadMethods, RegistrationIndex);
        registration.MapMethods("/{id}/page/{lower}/{upper}.json", ReadMethods, RegistrationPage);
        registration.MapMethods("/{id}/{version}.json", ReadMethods, RegistrationLeaf);
        return registration;
    }

    private static async Task<IResult> Readme(
        [FromRoute(Name = "lower_id")] string id,
        [FromRoute(Name = "lower_version")] string version,
        HttpContext http,
        PackageContentService service,
        CancellationToken ct
    )
    {
        if (PackageIdentityValidator.Validate(id, version) is not Success<PackageIdentity> valid)
            return TypedResults.NotFound();

        var readme = await service.GetEmbeddedFileAsync(valid.Value, "readme", ct);
        if (readme is null)
            return TypedResults.NotFound();

        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Bytes(readme, "text/plain; charset=utf-8");
    }

    private static async Task<IResult> RegistrationIndex(
        string id,
        HttpContext http,
        PackageRegistrationService service,
        CancellationToken ct
    )
    {
        var baseUrl = http.HostUrl();
        var hive = http.GetEndpoint()!.Metadata.GetRequiredMetadata<RegistrationHive>();
        var index = await service.GetIndexAsync(
            id,
            baseUrl + hive.Path,
            baseUrl + ContentPath,
            hive.IncludeSemVer2,
            ct
        );
        return http.ReadJson(index);
    }

    private static async Task<IResult> RegistrationPage(
        string id,
        string lower,
        string upper,
        HttpContext http,
        PackageRegistrationService service,
        CancellationToken ct
    )
    {
        if (
            PackageIdentityValidator.Validate(id, lower) is not Success<PackageIdentity> start
            || PackageIdentityValidator.Validate(id, upper) is not Success<PackageIdentity> end
        )
            return TypedResults.NotFound();

        var baseUrl = http.HostUrl();
        var hive = http.GetEndpoint()!.Metadata.GetRequiredMetadata<RegistrationHive>();
        return http.ReadJson(
            await service.GetPageAsync(
                start.Value,
                end.Value,
                baseUrl + hive.Path,
                baseUrl + ContentPath,
                hive.IncludeSemVer2,
                ct
            )
        );
    }

    private static async Task<IResult> RegistrationLeaf(
        string id,
        string version,
        HttpContext http,
        PackageRegistrationService service,
        CancellationToken ct
    )
    {
        if (PackageIdentityValidator.Validate(id, version) is not Success<PackageIdentity> valid)
            return TypedResults.NotFound();

        var baseUrl = http.HostUrl();
        var hive = http.GetEndpoint()!.Metadata.GetRequiredMetadata<RegistrationHive>();
        var leaf = await service.GetLeafAsync(
            valid.Value,
            baseUrl + hive.Path,
            baseUrl + ContentPath,
            hive.IncludeSemVer2,
            ct
        );
        return http.ReadJson(leaf);
    }

    private static async Task<IResult> Versions(
        string id,
        HttpContext http,
        PackageContentService service,
        CancellationToken ct
    )
    {
        var versions = await service.GetVersionsAsync(id, ct);
        return http.ReadJson(versions);
    }

    private static async Task<IResult> Download(
        string id,
        string version,
        string fileName,
        HttpContext http,
        PackageContentService service,
        CancellationToken ct
    )
    {
        if (PackageIdentityValidator.Validate(id, version) is not Success<PackageIdentity> valid)
            return TypedResults.NotFound();

        var identity = valid.Value;
        var normalizedId = identity.Id.ToLowerInvariant();
        if (fileName is "icon" or "license")
        {
            var bytes = await service.GetEmbeddedFileAsync(identity, fileName, ct);
            if (bytes is null)
                return TypedResults.NotFound();

            var contentType =
                fileName == "icon"
                    ? PackageAssetLinks.IconContentType(bytes)
                    : "text/plain; charset=utf-8";
            if (contentType is null)
                return TypedResults.NotFound();

            http.Response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.Bytes(bytes, contentType);
        }

        if (fileName.Equals(normalizedId + ".nuspec", StringComparison.OrdinalIgnoreCase))
        {
            var manifest = await service.GetManifestAsync(identity, ct);
            return manifest is null
                ? TypedResults.NotFound()
                : TypedResults.Bytes(manifest, "application/xml");
        }

        if (
            fileName.Equals(
                $"{normalizedId}.{identity.Version}.snupkg",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            var symbols = await service.OpenSymbolsAsync(identity, ct);
            return symbols is null
                ? TypedResults.NotFound()
                : TypedResults.File(symbols, "application/octet-stream", fileName);
        }

        if (
            !fileName.Equals(
                $"{normalizedId}.{identity.Version}.nupkg",
                StringComparison.OrdinalIgnoreCase
            )
        )
            return TypedResults.NotFound();

        var package = await service.OpenPackageDownloadAsync(identity, ct);
        if (package is null)
            return TypedResults.NotFound();

        if (HttpMethods.IsGet(http.Request.Method))
        {
            http.Response.OnStarting(() =>
                http.Response.StatusCode == StatusCodes.Status200OK
                    ? service.CountDownloadAsync(package.VersionId, ct)
                    : Task.CompletedTask
            );
        }

        return TypedResults.File(
            package.Stream,
            "application/octet-stream",
            fileName,
            lastModified: package.PublishedAt,
            entityTag: package.Sha512 is null
                ? null
                : new EntityTagHeaderValue($"\"{package.Sha512}\""),
            enableRangeProcessing: true
        );
    }

    private sealed record RegistrationHive(string Path, bool IncludeSemVer2);
}
