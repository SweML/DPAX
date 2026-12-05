namespace Dpax.Endpoints;

public static class NuGetEndpoints
{
    public static IEndpointRouteBuilder MapNuGetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v3");

        group.MapGet("/index.json", NuGetHandlers.ServiceIndex);
        PackageReadEndpoints.Map(group);

        group
            .MapGet("/search", NuGetHandlers.Search)
            .WithMetadata([
                new NuGetResourceMetadata("SearchQueryService", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-beta", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-rc", "/v3/search"),
                new NuGetResourceMetadata("SearchQueryService/3.5.0", "/v3/search"),
            ]);

        group
            .MapPut("/package", NuGetHandlers.PublishPackage)
            .Produces(StatusCodes.Status201Created)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType)
            .WithMetadata(new NuGetResourceMetadata("PackagePublish/2.0.0", "/v3/package"));

        return group;
    }
}
