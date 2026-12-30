namespace Dpax.Features.Packages.Dtos;

public class PackageVersionDto
{
    public Guid Id { get; set; }
    public required string Version { get; set; }
    public bool IsListed { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
    public long DownloadCount { get; set; }
}
