using Dpax.NuGet.Contracts;

namespace Dpax.Features.Packages;

internal static class PackageStorage
{
    internal static string GetPath(PackageIdentity identity) =>
        $"packages/{identity.Id.ToLowerInvariant()}/{identity.Version}/package.nupkg";
}
