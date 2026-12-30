namespace Dpax.NuGet.Contracts;

public interface IPackageSearch
{
    Task<PackageSearchPage> SearchPackagesAsync(
        PackageSearchQuery query,
        CancellationToken ct
    );

    Task<PackageAutocompleteResult> AutocompleteAsync(
        PackageAutocompleteQuery query,
        CancellationToken ct
    );
}
