namespace Dpax.Features.ApiKeys;

public sealed class PublishingOptions
{
    public const string SectionName = "Publishing";

    public string? ApiKey { get; set; }
    public bool RequireReadKey { get; set; }
}
