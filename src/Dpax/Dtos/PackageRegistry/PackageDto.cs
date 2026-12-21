namespace Dpax.Dtos.PackageRegistry;

public class PackageDto
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public LatestListedVersionDto? Version { get; set; }
}
