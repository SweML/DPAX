namespace Dpax.Persistence.Entities;

public sealed class PackageVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PackageId { get; set; }
    public Package Package { get; set; } = null!;

    public required string Version { get; set; }
    public required string NormalizedVersion { get; set; }
    public bool IsPrerelease { get; set; }
    public bool? RequiresSemVer2 { get; set; }

    public required string Authors { get; set; }
    public required string Description { get; set; }
    public string? Title { get; set; }
    public string? Tags { get; set; }
    public string? ProjectUrl { get; set; }
    public string? IconLink { get; set; }
    public string? LicenseLink { get; set; }
    public string? LicenseExpression { get; set; }
    public bool AssetLinksIndexed { get; set; }
    public string[]? PackageTypes { get; set; } = ["Dependency"];

    public bool IsListed { get; set; } = true;
    public DateTimeOffset PublishedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public long PackageSizeBytes { get; set; }
    public string? PackageSha512 { get; set; }
    public long DownloadCount { get; set; }
}
