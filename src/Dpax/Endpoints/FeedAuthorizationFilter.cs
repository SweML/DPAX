using System.Net.Http.Headers;
using System.Text;
using Dpax.Configuration;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Dpax.Services.Package;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dpax.Endpoints;

internal sealed class FeedAuthorizationFilter(
    PackageWriteAuthorizer authorizer,
    IOptions<PublishingOptions> options
) : IEndpointFilter
{
    internal const string ApiKeyHeader = "X-NuGet-ApiKey";

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var http = context.HttpContext;
        var request = http.Request;
        var read =
            HttpMethods.IsGet(request.Method)
            || HttpMethods.IsHead(request.Method);
        if (read && !options.Value.RequireReadKey)
            return await next(context);
        if (read)
            http.Response.Headers.CacheControl = "private, no-store";
        var keys = request.Headers[ApiKeyHeader];
        var secret =
            keys.Count == 1 ? keys[0]
            : read && keys.Count == 0 ? ReadBasicPassword(request)
            : null;
        if (authorizer.IsAllowed(secret))
            return await next(context);
        if (
            secret is { Length: 69 }
            && secret.StartsWith("dpax_", StringComparison.Ordinal)
        )
        {
            var db = http.RequestServices.GetRequiredService<DpaxDbContext>();
            var digest = FeedKey.Hash(secret);
            var now = DateTimeOffset.UtcNow;
            var access = await db
                .FeedKeys.Where(key =>
                    key.Digest == digest && key.ExpiresAtUtc > now
                )
                .Select(key => (bool?)key.CanWrite)
                .SingleOrDefaultAsync(http.RequestAborted);
            if (access.HasValue)
            {
                if (!read && !access.Value)
                    return TypedResults.StatusCode(
                        StatusCodes.Status403Forbidden
                    );
                return await next(context);
            }
        }
        http.Response.Headers.WWWAuthenticate = read
            ? "Basic realm=\"Dpax\""
            : "NuGetApiKey";
        return TypedResults.Unauthorized();
    }

    private static string? ReadBasicPassword(HttpRequest request)
    {
        if (
            !AuthenticationHeaderValue.TryParse(
                request.Headers.Authorization,
                out var header
            )
            || !header.Scheme.Equals(
                "Basic",
                StringComparison.OrdinalIgnoreCase
            )
            || header.Parameter is null
        )
            return null;
        Span<byte> bytes = stackalloc byte[1024];
        if (
            !Convert.TryFromBase64String(header.Parameter, bytes, out var count)
        )
            return null;
        var credentials = bytes[..count];
        var colon = credentials.IndexOf((byte)':');
        return colon < 0
            ? null
            : Encoding.UTF8.GetString(credentials[(colon + 1)..]);
    }
}
