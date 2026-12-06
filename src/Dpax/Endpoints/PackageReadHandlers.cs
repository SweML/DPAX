using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Dpax.Endpoints;

internal static class PackageReadHandlers
{
    internal static async Task<IResult> Readme(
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

    internal static async Task<IResult> RegistrationIndex(
        string id,
        HttpContext http,
        PackageRegistrationService service,
        CancellationToken ct
    )
    {
        var baseUrl = http.HostUrl();
        var hive = http.GetEndpoint()!
            .Metadata.GetRequiredMetadata<PackageReadEndpoints.RegistrationHive>();
        var index = await service.GetIndexAsync(
            id,
            baseUrl + hive.Path,
            baseUrl + PackageReadEndpoints.ContentPath,
            hive.IncludeSemVer2,
            ct
        );
        return http.ReadJson(index);
    }

    internal static async Task<IResult> RegistrationPage(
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
        var hive = http.GetEndpoint()!
            .Metadata.GetRequiredMetadata<PackageReadEndpoints.RegistrationHive>();
        return http.ReadJson(
            await service.GetPageAsync(
                start.Value,
                end.Value,
                baseUrl + hive.Path,
                baseUrl + PackageReadEndpoints.ContentPath,
                hive.IncludeSemVer2,
                ct
            )
        );
    }

    internal static async Task<IResult> RegistrationLeaf(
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
        var hive = http.GetEndpoint()!
            .Metadata.GetRequiredMetadata<PackageReadEndpoints.RegistrationHive>();
        var leaf = await service.GetLeafAsync(
            valid.Value,
            baseUrl + hive.Path,
            baseUrl + PackageReadEndpoints.ContentPath,
            hive.IncludeSemVer2,
            ct
        );
        return http.ReadJson(leaf);
    }

    internal static async Task<IResult> Versions(
        string id,
        HttpContext http,
        PackageContentService service,
        CancellationToken ct
    )
    {
        var versions = await service.GetVersionsAsync(id, ct);
        return http.ReadJson(versions);
    }

    internal static async Task<IResult> Download(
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
}
