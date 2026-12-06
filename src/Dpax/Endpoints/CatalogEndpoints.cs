using Dpax.Extensions;
using Dpax.Services;

namespace Dpax.Endpoints;

internal static class CatalogEndpoints
{
    private const string Path = "/v3/catalog/";
    private static readonly string[] ReadMethods = ["GET", "HEAD"];

    public static void Map(RouteGroupBuilder group)
    {
        var catalog = group.MapGroup("/catalog");
        catalog
            .MapMethods("/index.json", ReadMethods, Index)
            .WithMetadata(new NuGetResourceMetadata("Catalog/3.0.0", Path + "index.json"));
        catalog.MapMethods("/page/{page:long}.json", ReadMethods, Page);
        catalog.MapMethods("/data/{id:guid}.json", ReadMethods, Leaf);
    }

    private static async Task<IResult> Index(
        HttpContext http,
        CatalogService service,
        CancellationToken ct
    ) => http.ReadJson(await service.GetIndexAsync(http.HostUrl() + Path, ct));

    private static async Task<IResult> Page(
        long page,
        HttpContext http,
        CatalogService service,
        CancellationToken ct
    ) => http.ReadJson(await service.GetPageAsync(page, http.HostUrl() + Path, ct));

    private static async Task<IResult> Leaf(
        Guid id,
        HttpContext http,
        CatalogService service,
        CancellationToken ct
    ) => http.ReadJson(await service.GetLeafAsync(id, http.HostUrl() + Path, ct));
}
