using Microsoft.AspNetCore.ResponseCompression;

namespace Dpax.Extensions;

internal static class ResponseCompressionExtensions
{
    internal static RouteGroupBuilder WithResponseCompression(
        this RouteGroupBuilder group
    )
    {
        // Wrap each handler after its request delegate has been built.
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
        {
            var provider =
                endpoint.ApplicationServices.GetRequiredService<IResponseCompressionProvider>();
            endpoint.RequestDelegate =
                new ResponseCompressionMiddleware(
                    endpoint.RequestDelegate!,
                    provider
                ).Invoke;
        });

        return group;
    }
}
