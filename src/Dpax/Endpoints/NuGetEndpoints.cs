namespace Dpax.Endpoints;

public static class NuGetEndpoints
{
    public static IEndpointRouteBuilder MapNuGetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v3");

        group.MapGet("/index.json", NuGetHandlers.ServiceIndex);
        group
            .MapGet("/search", NuGetHandlers.Search)
            .WithMetadata([
                new NuGetResourceMetadata("SearchQueryService", "/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-beta", "/search"),
                new NuGetResourceMetadata("SearchQueryService/3.0.0-rc", "/search"),
                new NuGetResourceMetadata("SearchQueryService/3.5.0", "/search"),
            ]);

        return group;
    }
}
