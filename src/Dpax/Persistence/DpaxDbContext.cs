using Dpax.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Persistence;

public sealed class DpaxDbContext(DbContextOptions<DpaxDbContext> options) : DbContext(options)
{
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<PackageVersion> PackageVersions => Set<PackageVersion>();
    public DbSet<CatalogEvent> CatalogEvents => Set<CatalogEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var packages = modelBuilder.Entity<Package>();
        packages.HasKey(package => package.Id);
        packages.Property(package => package.Id).ValueGeneratedNever();
        packages.Property(package => package.NormalizedId).HasMaxLength(100).UseCollation("NOCASE");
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
            .HasIndex(version => new { version.PackageId, version.NormalizedVersion })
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

        var catalogEvents = modelBuilder.Entity<CatalogEvent>();
        catalogEvents.HasKey(entry => entry.Id);
        catalogEvents.Property(entry => entry.Id).ValueGeneratedNever();
        catalogEvents.HasIndex(entry => entry.Sequence).IsUnique();
        catalogEvents
            .HasOne(entry => entry.PackageVersion)
            .WithMany()
            .HasForeignKey(entry => entry.PackageVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
