using Dpax.Extensions;

namespace Dpax.Endpoints;

internal static class PackageReadEndpoints
{
    private const string RegistrationRoute = "/registration";
    internal const string RegistrationPath = "/v3" + RegistrationRoute + "/";
    internal const string ContentPath = "/v3/flatcontainer/";
    private const string ReadmeTemplate = "/flatcontainer/{lower_id}/{lower_version}/readme";
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    internal static void Map(RouteGroupBuilder group)
    {
        MapRegistration(
                group,
                RegistrationRoute,
                includeSemVer2: true,
                "RegistrationsBaseUrl/3.6.0"
            )
            .WithResponseCompression();
        MapRegistration(
                group,
                "/registration-gz",
                includeSemVer2: false,
                "RegistrationsBaseUrl/3.4.0"
            )
            .WithResponseCompression();
        MapRegistration(
            group,
            "/registration-legacy",
            includeSemVer2: false,
            "RegistrationsBaseUrl",
            "RegistrationsBaseUrl/3.0.0-beta",
            "RegistrationsBaseUrl/3.0.0-rc"
        );

        var content = group
            .MapGroup("/flatcontainer")
            .WithMetadata(new NuGetResourceMetadata("PackageBaseAddress/3.0.0", ContentPath));
        content.MapMethods("/{id}/index.json", ReadMethods, PackageReadHandlers.Versions);
        content.MapMethods("/{id}/{version}/{fileName}", ReadMethods, PackageReadHandlers.Download);
        group
            .MapMethods(ReadmeTemplate, ReadMethods, PackageReadHandlers.Readme)
            .WithMetadata(
                new NuGetResourceMetadata("ReadmeUriTemplate/6.13.0", "/v3" + ReadmeTemplate)
            );
    }

    private static RouteGroupBuilder MapRegistration(
        RouteGroupBuilder group,
        string route,
        bool includeSemVer2,
        params string[] resourceTypes
    )
    {
        string path = "/v3" + route + "/";
        var registration = group
            .MapGroup(route)
            .WithMetadata(new RegistrationHive(path, includeSemVer2));
        foreach (string resourceType in resourceTypes)
            registration.WithMetadata(new NuGetResourceMetadata(resourceType, path));

        registration.MapMethods(
            "/{id}/index.json",
            ReadMethods,
            PackageReadHandlers.RegistrationIndex
        );
        registration.MapMethods(
            "/{id}/page/{lower}/{upper}.json",
            ReadMethods,
            PackageReadHandlers.RegistrationPage
        );
        registration.MapMethods(
            "/{id}/{version}.json",
            ReadMethods,
            PackageReadHandlers.RegistrationLeaf
        );
        return registration;
    }

    internal sealed record RegistrationHive(string Path, bool IncludeSemVer2);
}
