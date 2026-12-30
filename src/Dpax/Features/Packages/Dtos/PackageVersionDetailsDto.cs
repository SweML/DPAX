namespace Dpax.Features.Packages.Dtos;

public class PackageVersionDetailsDto
{
    public Guid Id { get; set; }
    public required string PackageName { get; set; }
    public required string Version { get; set; }
    public required string NormalizedVersion { get; set; }
    public required string Description { get; set; }
    public string? Tags { get; set; }
    public string? ProjectUrl { get; set; }
    public string[]? PackageTypes { get; set; }
    public bool IsPrerelease { get; set; }
    public bool IsListed { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
    public long PackageSizeBytes { get; set; }
    public long DownloadCount { get; set; }
}
