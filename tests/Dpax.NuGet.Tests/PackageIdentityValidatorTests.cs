using Dpax.NuGet.Contracts;
using Dpax.Results;

namespace Dpax.NuGet.Tests;

public sealed class PackageIdentityValidatorTests
{
    [Theory]
    [InlineData("Example.Tools", "1.2.3.0-RC.1+build.9", "1.2.3-rc.1")]
    [InlineData("Example_Tools", "1.2", "1.2.0")]
    public void Validate_PreservesIdAndNormalizesVersion(
        string id,
        string version,
        string expectedVersion
    )
    {
        var result = PackageIdentityValidator.Validate(id, version);
        var identity = result switch
        {
            Success<PackageIdentity> success => success.Value,
            Failure<InvalidPackage> failure =>
                throw new InvalidOperationException(failure.Error.Message),
        };

        Assert.Equal(new PackageIdentity(id, expectedVersion), identity);
    }

    [Theory]
    [InlineData("", "1.0.0")]
    [InlineData("Example..Tools", "1.0.0")]
    [InlineData("Example/Tools", "1.0.0")]
    [InlineData("Example.Tools", "invalid")]
    public void Validate_RejectsInvalidIdentities(string id, string version)
    {
        var result = PackageIdentityValidator.Validate(id, version);

        Assert.True(result is Failure<InvalidPackage>);
    }
}
