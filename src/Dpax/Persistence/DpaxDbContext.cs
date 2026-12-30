using Dpax.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Persistence;

public sealed class DpaxDbContext(DbContextOptions<DpaxDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<FeedKey> FeedKeys => Set<FeedKey>();
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<PackageVersion> PackageVersions => Set<PackageVersion>();
    internal const string CreatedAt = "CreatedAtUtc";
    internal const string LastLogin = "LastLoginAtUtc";

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        foreach (
            var entry in ChangeTracker
                .Entries<IdentityUser>()
                .Where(entry => entry.State == EntityState.Added)
        )
            entry.Property<DateTimeOffset?>(CreatedAt).CurrentValue =
                DateTimeOffset.UtcNow;
        return base.SaveChangesAsync(
            acceptAllChangesOnSuccess,
            cancellationToken
        );
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder
            .Entity<IdentityUser>()
            .Property<DateTimeOffset?>(CreatedAt);
        modelBuilder
            .Entity<IdentityUser>()
            .Property<DateTimeOffset?>(LastLogin);

        var keys = modelBuilder.Entity<FeedKey>();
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
        var packages = modelBuilder.Entity<Package>();
        packages.HasKey(package => package.Id);
        packages.Property(package => package.Id).ValueGeneratedNever();
        packages
            .Property(package => package.NormalizedId)
            .HasMaxLength(100)
            .UseCollation("NOCASE");
        packages.Property(package => package.DisplayId).HasMaxLength(100);
        packages.HasIndex(package => package.NormalizedId).IsUnique();

        var versions = modelBuilder.Entity<PackageVersion>();
        versions.HasKey(version => version.Id);
        versions.Property(version => version.Id).ValueGeneratedNever();
        versions.Property(version => version.DownloadCount).HasDefaultValue(0L);
        versions
            .Property(version => version.NormalizedVersion)
            .HasMaxLength(255)
            .UseCollation("NOCASE");
        versions
            .HasIndex(version => new
            {
                version.PackageId,
                version.NormalizedVersion,
            })
            .IsUnique();
        // Search can check version eligibility using only this index.
        versions.HasIndex(version => new
        {
            version.PackageId,
            version.IsListed,
            version.IsPrerelease,
        });
        versions
            .HasOne(version => version.Package)
            .WithMany(package => package.Versions)
            .HasForeignKey(version => version.PackageId)
            .OnDelete(DeleteBehavior.Restrict);

        // SQLite can order UTC ticks; it cannot order DateTimeOffset values natively.
        versions
            .Property(version => version.PublishedAtUtc)
            .HasConversion(
                value => value.UtcTicks,
                value => new DateTimeOffset(value, TimeSpan.Zero)
            );
    }
}
