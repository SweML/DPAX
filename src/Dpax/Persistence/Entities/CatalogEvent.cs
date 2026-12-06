namespace Dpax.Persistence.Entities;

public sealed class CatalogEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PackageVersionId { get; set; }
    public PackageVersion PackageVersion { get; set; } = null!;
    public long Sequence { get; set; }
    public long CommittedAtUtcTicks { get; set; }
    public long PublishedAtUtcTicks { get; set; }
    public bool Listed { get; set; }
}
