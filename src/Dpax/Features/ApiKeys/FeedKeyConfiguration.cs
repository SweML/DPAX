using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dpax.Features.ApiKeys;

internal sealed class FeedKeyConfiguration : IEntityTypeConfiguration<FeedKey>
{
    public void Configure(EntityTypeBuilder<FeedKey> keys)
    {
        keys.ToTable("FeedKeys");
        keys.HasIndex(key => key.Digest).IsUnique();
        keys.Property(key => key.Name).HasMaxLength(100);
        keys.Property(key => key.Digest).HasMaxLength(64);
        keys.Property(key => key.CreatedAtUtc)
            .HasConversion(
                value => value.UtcTicks,
                value => new DateTimeOffset(value, TimeSpan.Zero)
            );
        keys.Property(key => key.ExpiresAtUtc)
            .HasConversion(
                value => value.UtcTicks,
                value => new DateTimeOffset(value, TimeSpan.Zero)
            );
    }
}
