using System.Runtime.CompilerServices;

namespace Dpax.Endpoints;

public static class NuGetEndpoints
{
    public static IEndpointRouteBuilder MapNuGetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v3");

        group.MapGet("/index.json", NuGetHandlers.ServiceIndex);
        group.MapGet("/search", NuGetHandlers.Search);

        return group;
    }
}
