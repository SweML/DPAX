namespace Dpax.Services.Package;

public sealed record PackageIdentity(string Id, string Version)
{
    public string StoragePath =>
        $"packages/{Id.ToLowerInvariant()}/{Version}/package.nupkg";
}
