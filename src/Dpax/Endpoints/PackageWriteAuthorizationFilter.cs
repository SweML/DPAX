using Dpax.Services.Package;

namespace Dpax.Endpoints;

internal sealed class PackageWriteAuthorizationFilter(
    PackageWriteAuthorizer authorizer
) : IEndpointFilter
{
    internal const string ApiKeyHeader = "X-NuGet-ApiKey";

    public ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var keys = context.HttpContext.Request.Headers[ApiKeyHeader];
        if (keys.Count == 1 && authorizer.IsAllowed(keys[0]))
            return next(context);

        context.HttpContext.Response.Headers.WWWAuthenticate = "NuGetApiKey";
        return ValueTask.FromResult<object?>(TypedResults.Unauthorized());
    }
}
