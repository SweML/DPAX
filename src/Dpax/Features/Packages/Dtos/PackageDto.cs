namespace Dpax.Features.Packages.Dtos;

public class PackageDto
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public LatestListedVersionDto? Version { get; set; }
}
