namespace Dpax.Persistence.Entities;

public sealed class Package
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string NormalizedId { get; set; }
    public required string DisplayId { get; set; }

    public ICollection<PackageVersion> Versions { get; set; } = [];
}
