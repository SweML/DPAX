using Dpax.Identity;

namespace Dpax.Endpoints.Users;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(
        this IEndpointRouteBuilder builder
    )
    {
        builder
            .MapGet("/users", UserHandlers.GetUsersAsync)
            .WithTags("Users")
            .WithSummary("List users")
            .WithDescription(
                "Administrators can view all accounts and their assigned roles. An empty roles array means a regular user."
            )
            .RequireAuthorization(policy =>
                policy.RequireRole(IdentityRoles.Admin)
            )
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return builder;
    }
}
