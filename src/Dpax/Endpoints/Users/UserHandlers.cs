using Dpax.Dtos;
using Dpax.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Endpoints.Users;

public static class UserHandlers
{
    internal static Task<List<UserDto>> GetUsersAsync(
        DpaxDbContext dbContext,
        CancellationToken ct
    ) =>
        dbContext
            .Users.OrderBy(user => user.UserName)
            .Select(user => new UserDto(
                user.Id,
                user.UserName,
                user.Email,
                dbContext
                    .UserRoles.Where(membership => membership.UserId == user.Id)
                    .Join(
                        dbContext.Roles.Where(role => role.Name != null),
                        membership => membership.RoleId,
                        role => role.Id,
                        (_, role) => role.Name!
                    )
                    .OrderBy(name => name)
                    .ToArray()
            ))
            .ToListAsync(ct);
}
