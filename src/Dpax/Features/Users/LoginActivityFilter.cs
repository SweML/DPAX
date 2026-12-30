using System.Security.Claims;
using Dpax.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Features.Users;

internal sealed class LoginActivityFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var http = context.HttpContext;
        var before = http.User;
        var result = await next(context);
        // Identity replaces the request principal only on successful sign-in.
        if (
            http.Request.Path.Equals(
                "/identity/login",
                StringComparison.OrdinalIgnoreCase
            )
            && !ReferenceEquals(before, http.User)
            && http.User.FindFirstValue(ClaimTypes.NameIdentifier) is string id
        )
        {
            var db = http.RequestServices.GetRequiredService<DpaxDbContext>();
            var now = DateTimeOffset.UtcNow;
            await db
                .Users.Where(user => user.Id == id)
                .ExecuteUpdateAsync(
                    setters =>
                        setters.SetProperty(
                            user =>
                                EF.Property<DateTimeOffset?>(
                                    user,
                                    UserActivityConfiguration.LastLogin
                                ),
                            now
                        ),
                    http.RequestAborted
                );
        }
        return result;
    }
}
