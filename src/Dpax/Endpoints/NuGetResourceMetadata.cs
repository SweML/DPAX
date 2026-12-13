namespace Dpax.Endpoints;

public sealed record NuGetResourceMetadata(
    string ResourceType,
    string RelativePath,
    string? Comment = null,
    bool RequiresHttps = false
);
