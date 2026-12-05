using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;

namespace Dpax.Endpoints;

internal static class PackageReadEndpoints
{
    internal const string RegistrationPath = "/v3/registration/";
    private const string ContentPath = "/v3/flatcontainer/";
    private const string ReadmeTemplate = "/flatcontainer/{lower_id}/{lower_version}/readme";
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    internal static void Map(RouteGroupBuilder group)
    {
        var registration = group
            .MapGroup("/registration")
            .WithMetadata(new NuGetResourceMetadata("RegistrationsBaseUrl/3.6.0", RegistrationPath))
            .WithResponseCompression();
        registration.MapMethods("/{id}/index.json", ReadMethods, RegistrationIndex);
        registration.MapMethods("/{id}/{version}.json", ReadMethods, RegistrationLeaf);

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

        var readme = await service.GetReadmeAsync(valid.Value, ct);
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
        var index = await service.GetIndexAsync(
            id,
            baseUrl + RegistrationPath,
            baseUrl + ContentPath,
            ct
        );
        return index is null ? TypedResults.NotFound() : TypedResults.Ok(index);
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
        var leaf = await service.GetLeafAsync(
            valid.Value,
            baseUrl + RegistrationPath,
            baseUrl + ContentPath,
            ct
        );
        return leaf is null ? TypedResults.NotFound() : TypedResults.Ok(leaf);
    }

    private static async Task<IResult> Versions(
        string id,
        PackageContentService service,
        CancellationToken ct
    )
    {
        var versions = await service.GetVersionsAsync(id, ct);
        return versions is null ? TypedResults.NotFound() : TypedResults.Ok(versions);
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
        if (fileName.Equals(normalizedId + ".nuspec", StringComparison.OrdinalIgnoreCase))
        {
            var manifest = await service.GetManifestAsync(identity, ct);
            return manifest is null
                ? TypedResults.NotFound()
                : TypedResults.Bytes(manifest, "application/xml");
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
