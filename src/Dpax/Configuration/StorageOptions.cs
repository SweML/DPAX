namespace Dpax.Configuration;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    // Relative paths are resolved against the application's content root.
    public string RootPath { get; set; } = "storage";
}
