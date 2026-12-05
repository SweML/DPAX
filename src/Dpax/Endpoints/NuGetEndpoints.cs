using Dpax.Services;

namespace Dpax.Endpoints;

public static class NuGetEndpoints
{
    public static IEndpointRouteBuilder MapNuGetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v3");

        group.MapMethods("/index.json", ["GET", "HEAD"], NuGetHandlers.ServiceIndex);
        PackageReadEndpoints.Map(group);
        CatalogEndpoints.Map(group);
        VulnerabilityEndpoints.Map(
            group,
            endpoints.ServiceProvider.GetRequiredService<VulnerabilityFeed>()
        );
        RepositorySignatureEndpoints.Map(
            group,
            endpoints.ServiceProvider.GetRequiredService<RepositoryCertificates>()
        );

        group
            .MapMethods("/search", ["GET", "HEAD"], NuGetHandlers.Search)
            .WithMetadata([
                new NuGetResourceMetadata("SearchQueryService", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-beta", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-rc", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.5.0", "/v3/search"),
            ]);

        group
            .MapMethods("/autocomplete", ["GET", "HEAD"], NuGetHandlers.Autocomplete)
            .WithMetadata([
                new NuGetResourceMetadata("SearchAutocompleteService", "/v3/autocomplete"),
                new NuGetResourceMetadata(
                    "SearchAutocompleteService/3.0.0-beta",
                    "/v3/autocomplete"
                ),
                new NuGetResourceMetadata("SearchAutocompleteService/3.0.0-rc", "/v3/autocomplete"),
                new NuGetResourceMetadata("SearchAutocompleteService/3.5.0", "/v3/autocomplete"),
            ]);

        var publishing = group
            .MapGroup("/package")
            .WithMetadata(new NuGetResourceMetadata("PackagePublish/2.0.0", "/v3/package"))
            .AddEndpointFilter<PackageWriteAuthorizationFilter>();

        publishing
            .MapPut("", NuGetHandlers.PublishPackage)
            .Produces(StatusCodes.Status201Created)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType)
            .Produces(StatusCodes.Status401Unauthorized);

        publishing
            .MapDelete("/{id}/{version}", NuGetHandlers.UnlistPackage)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);
        publishing
            .MapPost("/{id}/{version}", NuGetHandlers.RelistPackage)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group
            .MapPut("/symbolpackage", NuGetHandlers.PublishSymbols)
            .WithMetadata(
                new NuGetResourceMetadata("SymbolPackagePublish/4.9.0", "/v3/symbolpackage")
            )
            .AddEndpointFilter<PackageWriteAuthorizationFilter>()
            .Produces(StatusCodes.Status201Created)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<string>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType);

        return group;
    }
}
