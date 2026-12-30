using System.Security.Claims;
using Dpax.Features.Users;
using Dpax.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Dpax.Endpoints;

public static class IdentityEndpoints
{
    private const string _identityResourceName = "/identity";
    private const string _registerResourcePath =
        $"{_identityResourceName}/register";

    public static IEndpointRouteBuilder MapIdentityEndpoints(
        this IEndpointRouteBuilder endpoints
    )
    {
        var group = endpoints
            .MapGroup(_identityResourceName)
            .AddEndpointFilter<LoginActivityFilter>()
            .WithTags("Identity");

        group
            .MapIdentityApi<IdentityUser>()
            .Add(endpoint =>
            {
                if (
                    endpoint is RouteEndpointBuilder route
                    && string.Equals(
                        route.RoutePattern.RawText,
                        _registerResourcePath,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    endpoint.Metadata.Add(
                        new AuthorizeAttribute { Roles = IdentityRoles.Admin }
                    );
                }
            });

        group
            .MapPost(
                "/logout",
                async (
                    SignInManager<IdentityUser> signInManager,
                    [FromBody] object _
                ) =>
                {
                    await signInManager.SignOutAsync();
                    return TypedResults.NoContent();
                }
            )
            .WithSummary("Sign out")
            .WithDescription(
                "Clears the current sign-in cookie. Send an empty JSON object as the request body."
            )
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();

        group
            .MapGet("/me", (ClaimsPrincipal user) => TypedResults.Ok(
                    new
                    {
                        id = user.FindFirstValue(ClaimTypes.NameIdentifier),
                        email = user.FindFirstValue(ClaimTypes.Email),
                        userName = user.Identity?.Name,
                        isAdmin = user.IsInRole(IdentityRoles.Admin),
                    }
                ))
            .WithSummary("Get the current user")
            .WithDescription(
                "Returns the authenticated user's ID, email, username, and admin status."
            )
            .Produces(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();

        return group;
    }
}
