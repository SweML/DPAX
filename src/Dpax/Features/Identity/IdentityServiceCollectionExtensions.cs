using Dpax.Persistence;
using Microsoft.AspNetCore.Identity;

namespace Dpax.Features.Identity;

internal static class IdentityServiceCollectionExtensions
{
    internal static void AddDpaxIdentity(this IServiceCollection services)
    {
        services
            .AddIdentityApiEndpoints<IdentityUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<DpaxDbContext>();
        services.ConfigureApplicationCookie(options =>
            options.Cookie.Path = "/"
        );
        services.AddAuthorization();
    }
}
