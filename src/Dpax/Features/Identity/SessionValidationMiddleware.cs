using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Dpax.Features.Identity;

// Validate both cookie and bearer principals on the next request after a security stamp change.
internal sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        SignInManager<IdentityUser> signIn
    )
    {
        if (
            context.User.Identity?.IsAuthenticated == true
            && await signIn.ValidateSecurityStampAsync(context.User) is null
        )
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
        await next(context);
    }
}
