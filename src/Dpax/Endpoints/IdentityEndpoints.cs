using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Dpax.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(
        this IEndpointRouteBuilder endpoints
    )
    {
        var group = endpoints
            .MapGroup("/identity")
            .WithTags("Identity");

        group.MapIdentityApi<IdentityUser>();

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
            .RequireAuthorization();

        group
            .MapGet("/me", (ClaimsPrincipal user) => TypedResults.Ok(
                    new
                    {
                        id = user.FindFirstValue(
                            ClaimTypes.NameIdentifier
                        ),
                        email = user.FindFirstValue(ClaimTypes.Email),
                        userName = user.Identity?.Name,
                    }
                ))
            .RequireAuthorization();

        return group;
    }
}
