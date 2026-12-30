using Dpax.Features.Identity;

namespace Dpax.Features.Packages;

public static class PackageEndpoints
{
    public static IEndpointRouteBuilder MapPackageEndpoints(
        this IEndpointRouteBuilder builder
    )
    {
        var group = builder.MapGroup("/packages").RequireAuthorization();

        group
            .MapGet("/", PackageHandlers.GetPackagesAsync)
            .WithSummary("List packages")
            .WithDescription(
                "Returns packages and, when available, their latest listed release."
            );

        group
            .MapGet("/{packageId:guid}", PackageHandlers.GetPackageAsync)
            .WithSummary("Get a package")
            .WithDescription(
                "Returns the package and metadata for its latest listed release when available."
            );

        group
            .MapGet(
                "/{packageId:guid}/versions",
                PackageHandlers.GetVersionsAsync
            )
            .WithSummary("List versions for a package")
            .WithDescription(
                "Returns listed and unlisted versions in descending NuGet version order."
            );

        group
            .MapGet(
                "/{packageId:guid}/versions/{versionId:guid}",
                PackageHandlers.GetVersionAsync
            )
            .WithSummary("Get version details")
            .WithDescription(
                "Returns metadata and listing status for a package version."
            );

        group
            .MapPatch(
                "/{packageId:guid}/versions/{versionId:guid}",
                PackageHandlers.SetVersionListingAsync
            )
            .WithSummary("Set package version listing status")
            .WithDescription(
                "Sets whether a version appears in package discovery. Requires the Admin role."
            )
            .RequireAuthorization(policy =>
                policy.RequireRole(IdentityRoles.Admin)
            )
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return builder;
    }
}
