using Dpax.NuGet.Dtos;

namespace Dpax.NuGet;

public static class NuGetEndpoints
{
    public const string PublishResourceType = "PackagePublish/2.0.0";

    public static IServiceCollection AddNuGetProtocol(
        this IServiceCollection services
    ) => services.AddSingleton<ServiceIndexService>();

    public static RouteGroupBuilder MapNuGetEndpoints<TAuthorizationFilter>(
        this IEndpointRouteBuilder endpoints
    )
        where TAuthorizationFilter : IEndpointFilter
    {
        var group = endpoints
            .MapGroup("/v3")
            .WithTags("NuGet")
            .AddEndpointFilter<TAuthorizationFilter>();

        group
            .MapGet("/index.json", NuGetHandlers.ServiceIndex)
            .WithSummary("Get the NuGet service index")
            .WithDescription(
                "Lists the protocol resources and URLs available on this feed."
            )
            .Produces<ServiceIndexDto>();
        PackageReadEndpoints.Map(group);

        group
            .MapMethods("/search", ["GET", "HEAD"], NuGetHandlers.Search)
            .WithSummary("Search packages")
            .WithDescription(
                "Searches listed packages with paging and optional prerelease, SemVer, and package-type filters. HEAD validates paging and returns headers only."
            )
            .Produces<SearchResponseDto>()
            .Produces<string>(StatusCodes.Status400BadRequest)
            .WithMetadata([
                new NuGetResourceMetadata("SearchQueryService", "/v3/search"),
                new NuGetResourceMetadata(
                    "SearchQueryService/3.0.0-beta",
                    "/v3/search"
                ),
                new NuGetResourceMetadata(
                    "SearchQueryService/3.0.0-rc",
                    "/v3/search"
                ),
                new NuGetResourceMetadata(
                    "SearchQueryService/3.5.0",
                    "/v3/search"
                ),
            ]);

        group
            .MapMethods(
                "/autocomplete",
                ["GET", "HEAD"],
                NuGetHandlers.Autocomplete
            )
            .WithSummary("Autocomplete package IDs or versions")
            .WithDescription(
                "Returns matching package IDs for q, or versions for an exact package id. Paging applies to ID suggestions."
            )
            .Produces<AutocompleteResponseDto>()
            .Produces<string>(StatusCodes.Status400BadRequest)
            .WithMetadata([
                new NuGetResourceMetadata(
                    "SearchAutocompleteService",
                    "/v3/autocomplete"
                ),
                new NuGetResourceMetadata(
                    "SearchAutocompleteService/3.0.0-beta",
                    "/v3/autocomplete"
                ),
                new NuGetResourceMetadata(
                    "SearchAutocompleteService/3.0.0-rc",
                    "/v3/autocomplete"
                ),
                new NuGetResourceMetadata(
                    "SearchAutocompleteService/3.5.0",
                    "/v3/autocomplete"
                ),
            ]);

        var publishing = group
            .MapGroup("/package")
            .WithMetadata(
                new NuGetResourceMetadata(PublishResourceType, "/v3/package")
            );

        publishing
            .MapPut("", NuGetHandlers.PublishPackage)
            .WithSummary("Publish a package")
            .WithDescription(
                "Uploads a .nupkg as the first part of a multipart form. A package ID and version can only be published once."
            )
            .Produces(StatusCodes.Status201Created)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType)
            .Produces(StatusCodes.Status401Unauthorized);

        publishing
            .MapDelete("/{id}/{version}", NuGetHandlers.UnlistPackage)
            .WithSummary("Unlist a package version")
            .WithDescription(
                "Hides the version from discovery while keeping it available for direct restore."
            )
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);
        publishing
            .MapPost("/{id}/{version}", NuGetHandlers.RelistPackage)
            .WithSummary("Relist a package version")
            .WithDescription(
                "Makes an unlisted version eligible for discovery again."
            )
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return group;
    }
}
