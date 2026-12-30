namespace Dpax.NuGet;

public sealed record NuGetResourceMetadata(
    string ResourceType,
    string RelativePath,
    string? Comment = null
);
