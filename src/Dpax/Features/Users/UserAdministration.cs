using Dpax.Features.Identity;
using Dpax.Features.Users.Dtos;
using Dpax.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace Dpax.Features.Users;

internal sealed class UserAdministration(
    DpaxDbContext db,
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn
)
{
    internal Task<IResult> UpdateAsync(
        string id,
        UpdateUserRequest request,
        CancellationToken ct
    )
    {
        if (request.IsAdmin.HasValue == request.IsDisabled.HasValue)
            return Task.FromResult(
                HttpResults.BadRequest(
                    "Specify either admin access or disabled status."
                )
            );
        return ChangeAsync(
            id,
            async user =>
            {
                if (request.IsAdmin is bool admin)
                {
                    if (
                        await users.IsInRoleAsync(user, IdentityRoles.Admin)
                        == admin
                    )
                        return IdentityResult.Success;
                    var result = admin
                        ? await users.AddToRoleAsync(user, IdentityRoles.Admin)
                        : await users.RemoveFromRoleAsync(
                            user,
                            IdentityRoles.Admin
                        );
                    if (!result.Succeeded)
                        return result;
                }
                else
                {
                    user.LockoutEnabled = true;
                    user.LockoutEnd =
                        request.IsDisabled == true
                            ? DateTimeOffset.MaxValue
                            : null;
                    user.AccessFailedCount = 0;
                }
                return await users.UpdateSecurityStampAsync(user);
            },
            ct
        );
    }

    internal Task<IResult> DeleteAsync(string id, CancellationToken ct) =>
        ChangeAsync(id, users.DeleteAsync, ct);

    internal Task<IResult> ResetPasswordAsync(
        string id,
        string password,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(password))
            return Task.FromResult(
                HttpResults.BadRequest("Enter a new password.")
            );
        return ChangeAsync(
            id,
            async user =>
                await users.ResetPasswordAsync(
                    user,
                    await users.GeneratePasswordResetTokenAsync(user),
                    password
                ),
            ct
        );
    }

    private async Task<IResult> ChangeAsync(
        string id,
        Func<IdentityUser, Task<IdentityResult>> change,
        CancellationToken ct
    )
    {
        // Recheck the actor after acquiring SQLite's write lock. Every change must leave this other admin active.
        await using var transaction = await db.Database.BeginTransactionAsync(
            ct
        );
        var actor = await users.GetUserAsync(signIn.Context.User);
        if (actor == null)
            return HttpResults.Unauthorized();
        await db.Entry(actor).ReloadAsync(ct);
        if (
            db.Entry(actor).State == EntityState.Detached
            || await users.IsLockedOutAsync(actor)
            || !await users.IsInRoleAsync(actor, IdentityRoles.Admin)
        )
            return HttpResults.Forbid();
        if (actor.Id == id)
            return HttpResults.Conflict(
                "You cannot manage your own account here."
            );
        var target = await users.FindByIdAsync(id);
        if (target == null)
            return HttpResults.NotFound();
        var result = await change(target);
        if (!result.Succeeded)
            return HttpResults.ValidationProblem(
                result
                    .Errors.GroupBy(e => e.Code)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(e => e.Description).ToArray()
                    )
            );
        await transaction.CommitAsync(ct);
        return HttpResults.NoContent();
    }
}
