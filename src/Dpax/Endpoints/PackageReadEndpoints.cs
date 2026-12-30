using Dpax.Dtos;
using Dpax.Extensions;
using Dpax.Features.Packages;
using Dpax.Results;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Mvc;
using NuGet.Versioning;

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
        var versions = await service.GetVersionsAsync(id, ct);
        if (versions.Count == 0)
            return TypedResults.NotFound();

        var baseUrl = http.HostUrl();
        var page = new RegistrationPageDto(
            baseUrl
                + RegistrationPath
                + id.ToLowerInvariant()
                + "/index.json#page",
            versions.Count,
            versions[0].NormalizedVersion,
            versions[^1].NormalizedVersion,
            [.. versions.Select(version => CreateLeaf(version, baseUrl))]
        );
        return TypedResults.Ok(new RegistrationIndexDto(1, [page]));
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

        var entry = await service.GetVersionAsync(valid.Value, ct);
        return entry is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(CreateLeaf(entry, http.HostUrl()));
    }

    private static RegistrationLeafDto CreateLeaf(
        PackageVersionMetadata version,
        string baseUrl
    )
    {
        string id = version.NormalizedId;
        string normalizedVersion = version.NormalizedVersion;
        string registration = $"{baseUrl}{RegistrationPath}{id}/";
        string leafUrl = registration + normalizedVersion + ".json";
        var catalogEntry = new CatalogEntryDto(
            leafUrl + "#catalogEntry",
            version.Id,
            NuGetVersion.Parse(version.Version).ToFullString(),
            version.Authors,
            version.Description,
            version.Title,
            version.Tags,
            version.ProjectUrl,
            version.IsListed,
            version.PublishedAtUtc
        );
        return new RegistrationLeafDto(
            leafUrl,
            version.IsListed,
            version.PublishedAtUtc,
            registration + "index.json",
            $"{baseUrl}{ContentPath}{id}/{normalizedVersion}/{id}.{normalizedVersion}.nupkg",
            catalogEntry
        );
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
            : TypedResults.Ok(new PackageVersionsDto(versions));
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
