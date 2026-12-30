using Dpax.Dtos;
using Dpax.Identity;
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
                    .ToArray(),
                user.LockoutEnabled
                    && user.LockoutEnd == DateTimeOffset.MaxValue,
                EF.Property<DateTimeOffset?>(user, DpaxDbContext.CreatedAt),
                EF.Property<DateTimeOffset?>(user, DpaxDbContext.LastLogin)
            ))
            .ToListAsync(ct);

    internal static Task<IResult> UpdateUserAsync(
        string id,
        UpdateUserRequest request,
        UserAdministration service,
        CancellationToken ct
    ) => service.UpdateAsync(id, request, ct);

    internal static Task<IResult> DeleteUserAsync(
        string id,
        UserAdministration service,
        CancellationToken ct
    ) => service.DeleteAsync(id, ct);

    internal static Task<IResult> ResetPasswordAsync(
        string id,
        ResetUserPasswordRequest request,
        UserAdministration service,
        CancellationToken ct
    ) => service.ResetPasswordAsync(id, request.Password, ct);
}
