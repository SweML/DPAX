namespace Dpax.Features.Packages.Dtos;

public sealed class LatestListedVersionDetailsDto : PackageVersionDetailsDto
{
    public required string Authors { get; set; }
    public string? Title { get; set; }
}
