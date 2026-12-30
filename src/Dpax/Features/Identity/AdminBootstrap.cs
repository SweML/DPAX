using System.Security.Cryptography;
using Dpax.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Features.Identity;

internal static class AdminBootstrap
{
    internal static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken ct
    )
    {
        var email = configuration["AdminBootstrap:Email"]?.Trim();
        var password = configuration["AdminBootstrap:Password"];
        var generatePassword =
            string.IsNullOrEmpty(password)
            && configuration.GetValue<bool>("AdminBootstrap:GeneratePassword");
        if (
            !generatePassword
            && string.IsNullOrEmpty(email)
            && string.IsNullOrEmpty(password)
        )
            return;

        var database = services.GetRequiredService<DpaxDbContext>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var users = services.GetRequiredService<UserManager<IdentityUser>>();

        // SQLite serializes the membership check and creation across app instances.
        await using var transaction =
            await database.Database.BeginTransactionAsync(ct);
        var role = await roles.FindByNameAsync(IdentityRoles.Admin);
        if (
            role is not null
            && await database.UserRoles.AnyAsync(
                membership => membership.RoleId == role.Id,
                ct
            )
        )
            return;

        if (generatePassword)
        {
            if (string.IsNullOrEmpty(email))
                email = "admin@dpax.invalid";

            password = $"Aa1!{RandomNumberGenerator.GetHexString(48)}";
        }

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException(
                "Admin bootstrap requires both AdminBootstrap:Email and AdminBootstrap:Password."
            );

        var normalizedName = users.NormalizeName(email);
        var normalizedEmail = users.NormalizeEmail(email);
        if (
            await users.Users.AnyAsync(
                user =>
                    user.NormalizedUserName == normalizedName
                    || user.NormalizedEmail == normalizedEmail,
                ct
            )
        )
            throw new InvalidOperationException(
                "The bootstrap admin email is already in use."
            );

        if (role is null)
            EnsureSucceeded(
                await roles.CreateAsync(new IdentityRole(IdentityRoles.Admin))
            );

        var admin = new IdentityUser(email) { Email = email };
        EnsureSucceeded(await users.CreateAsync(admin, password));
        EnsureSucceeded(await users.AddToRoleAsync(admin, IdentityRoles.Admin));
        await transaction.CommitAsync(ct);

        if (generatePassword)
            logger.LogWarning(
                "First admin created. Email: {BootstrapEmail}. Initial password: {BootstrapPassword}. Change this password after signing in.",
                email,
                password
            );
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Admin bootstrap failed ({string.Join(", ", result.Errors.Select(error => error.Code))})."
            );
    }
}
