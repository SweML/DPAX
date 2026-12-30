using Dpax.Results;

namespace Dpax.NuGet.Contracts;

public interface IPackagePublishing
{
    Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(
        Stream packageStream,
        CancellationToken ct
    );

    Task<bool> SetListingAsync(
        PackageIdentity identity,
        bool listed,
        CancellationToken ct
    );
}
