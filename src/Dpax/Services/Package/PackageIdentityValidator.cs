using System.Text.RegularExpressions;
using Dpax.Results;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public static partial class PackageIdentityValidator
{
    public static Result<PackageIdentity, InvalidPackage> Validate(
        string id,
        string version
    )
    {
        if (id.Length is 0 or > 100 || !PackageIdPattern().IsMatch(id))
        {
            return new Failure<InvalidPackage>(
                new InvalidPackage(
                    "Package ID must be at most 100 characters and contain letters, digits or underscores, separated by single dots or dashes."
                )
            );
        }

        if (!NuGetVersion.TryParse(version, out var parsedVersion))
            return new Failure<InvalidPackage>(
                new InvalidPackage(
                    "Package version is not a valid NuGet version."
                )
            );

        var normalizedVersion = parsedVersion
            .ToNormalizedString()
            .ToLowerInvariant();
        if (normalizedVersion.Length > 255)
            return new Failure<InvalidPackage>(
                new InvalidPackage(
                    "Normalized package version exceeds 255 characters."
                )
            );

        return new Success<PackageIdentity>(
            new PackageIdentity(id, normalizedVersion)
        );
    }

    [GeneratedRegex(
        @"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z",
        RegexOptions.NonBacktracking
    )]
    private static partial Regex PackageIdPattern();
}
