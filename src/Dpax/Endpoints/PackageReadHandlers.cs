using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;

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

        var readme = await service.GetReadmeAsync(valid.Value, ct);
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
        return index is null ? TypedResults.NotFound() : TypedResults.Ok(index);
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
        return leaf is null ? TypedResults.NotFound() : TypedResults.Ok(leaf);
    }

    internal static async Task<IResult> Versions(
        string id,
        PackageContentService service,
        CancellationToken ct
    )
    {
        var versions = await service.GetVersionsAsync(id, ct);
        return versions is null ? TypedResults.NotFound() : TypedResults.Ok(versions);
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

        var stream = await service.OpenPackageAsync(
            identity,
            HttpMethods.IsGet(http.Request.Method),
            ct
        );
        return stream is null
            ? TypedResults.NotFound()
            : TypedResults.File(stream, "application/octet-stream", fileName);
    }
}
