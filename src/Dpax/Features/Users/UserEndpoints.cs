using Dpax.Features.Identity;

namespace Dpax.Features.Users;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(
        this IEndpointRouteBuilder builder
    )
    {
        var users = builder
            .MapGroup("/users")
            .WithTags("Users")
            .RequireAuthorization(policy =>
                policy.RequireRole(IdentityRoles.Admin)
            );

        users
            .MapGet("", UserHandlers.GetUsersAsync)
            .WithSummary("List users")
            .WithDescription(
                "Administrators can view all accounts and their assigned roles. An empty roles array means a regular user."
            )
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        users
            .MapPatch("/{id}", UserHandlers.UpdateUserAsync)
            .WithSummary("Change admin access or disable or enable an account")
            .WithDescription(
                "Set either isAdmin or isDisabled on another account. Invalidates existing sessions."
            );
        users
            .MapPost("/{id}/password", UserHandlers.ResetPasswordAsync)
            .WithSummary(
                "Reset another user's password and invalidate their sessions"
            )
            .WithDescription(
                "Applies the Identity password policy to the new password. Only administrators can reset another account."
            );
        users
            .MapDelete("/{id}", UserHandlers.DeleteUserAsync)
            .WithSummary("Permanently delete an account")
            .WithDescription(
                "Administrators can delete another account and invalidate its active sessions."
            );
        return builder;
    }
}
