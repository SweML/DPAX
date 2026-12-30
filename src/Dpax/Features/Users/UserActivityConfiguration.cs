using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dpax.Features.Users;

internal sealed class UserActivityConfiguration
    : IEntityTypeConfiguration<IdentityUser>
{
    internal const string CreatedAt = "CreatedAtUtc";
    internal const string LastLogin = "LastLoginAtUtc";

    public void Configure(EntityTypeBuilder<IdentityUser> user)
    {
        user.Property<DateTimeOffset?>(CreatedAt);
        user.Property<DateTimeOffset?>(LastLogin);
    }
}
