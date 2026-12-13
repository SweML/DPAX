using Dpax.Dtos;
using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;

namespace Dpax.Endpoints;

internal static class PackageReadEndpoints
{
    internal const string RegistrationPath = "/v3/registration/";
    private const string ContentPath = "/v3/flatcontainer/";
    private static readonly string[] ReadMethods =
    [
        HttpMethods.Get,
        HttpMethods.Head,
    ];

    internal static void Map(RouteGroupBuilder group)
    {
        var registration = group
            .MapGroup("/registration")
            .WithMetadata(
                new NuGetResourceMetadata(
                    "RegistrationsBaseUrl/3.6.0",
                    RegistrationPath
                )
            )
            .WithResponseCompression();
        registration
            .MapMethods("/{id}/index.json", ReadMethods, RegistrationIndex)
            .WithSummary("Get package registration")
            .WithDescription(
                "Returns one registration page containing metadata for all versions, including unlisted versions."
            )
            .Produces<RegistrationIndexDto>()
            .Produces(StatusCodes.Status404NotFound);
        registration
            .MapMethods("/{id}/{version}.json", ReadMethods, RegistrationLeaf)
            .WithSummary("Get version registration")
            .WithDescription(
                "Returns metadata and the download URL for a specific package version."
            )
            .Produces<RegistrationLeafDto>()
            .Produces(StatusCodes.Status404NotFound);

        var content = group
            .MapGroup("/flatcontainer")
            .WithMetadata(
                new NuGetResourceMetadata(
                    "PackageBaseAddress/3.0.0",
                    ContentPath
                )
            );
        content
            .MapMethods("/{id}/index.json", ReadMethods, Versions)
            .WithSummary("List package versions")
            .WithDescription(
                "Returns normalized versions in NuGet version order, including unlisted versions."
            )
            .Produces<PackageVersionsDto>()
            .Produces(StatusCodes.Status404NotFound);
        content
            .MapMethods("/{id}/{version}/{fileName}", ReadMethods, Download)
            .WithSummary("Get a package archive or manifest")
            .WithDescription(
                "Use {id}.{version}.nupkg to download the archive or {id}.nuspec for its XML manifest. Only GET requests for the archive count as downloads."
            )
            .Produces<FileContentResult>(
                contentType: "application/octet-stream"
            )
            .Produces<FileContentResult>(contentType: "application/xml")
            .Produces(StatusCodes.Status404NotFound);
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
        if (
            PackageIdentityValidator.Validate(id, version)
            is not Success<PackageIdentity> valid
        )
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
        return versions is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(versions);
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
        if (
            PackageIdentityValidator.Validate(id, version)
            is not Success<PackageIdentity> valid
        )
            return TypedResults.NotFound();

        var identity = valid.Value;
        var normalizedId = identity.Id.ToLowerInvariant();
        if (
            fileName.Equals(
                normalizedId + ".nuspec",
                StringComparison.OrdinalIgnoreCase
            )
        )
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
