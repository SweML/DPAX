namespace Dpax.Configuration;

public sealed class FeedLinkOptions
{
    public const string SectionName = "FeedLinks";

    public string? PackageDetails { get; set; }

    public string? ReportAbuse { get; set; }
}
