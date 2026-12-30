using Dpax.Features.Identity;

namespace Dpax.Features.ApiKeys;

public static class ApiKeyEndpoints
{
    public static IEndpointRouteBuilder MapApiKeyEndpoints(
        this IEndpointRouteBuilder builder
    )
    {
        var group = builder
            .MapGroup("/api-keys")
            .WithTags("API keys")
            .RequireAuthorization(policy =>
                policy.RequireRole(IdentityRoles.Admin)
            );
        group
            .MapGet("", ApiKeyHandlers.ListAsync)
            .WithSummary("List feed key metadata")
            .WithDescription(
                "Lists names, permissions and expiry dates. Secrets are never returned."
            );
        group
            .MapPost("", ApiKeyHandlers.CreateAsync)
            .WithSummary("Create a feed key")
            .WithDescription(
                "Returns the secret once. Set ttlDays between 1 and 365."
            );
        group
            .MapDelete("/{id:guid}", ApiKeyHandlers.RevokeAsync)
            .WithSummary("Revoke a feed key immediately")
            .WithDescription(
                "Deletes the stored digest and metadata for this key."
            );
        return builder;
    }
}
