using Dpax.Extensions;
using Dpax.Services;

namespace Dpax.Endpoints;

internal static class RepositorySignatureEndpoints
{
    private const string Path = "/v3/repository-signatures";
    private static readonly string[] ReadMethods = ["GET", "HEAD"];

    public static void Map(RouteGroupBuilder group, RepositoryCertificates certificates)
    {
        if (certificates.Entries.Count == 0)
            return;

        var signatures = group.MapGroup("/repository-signatures");
        signatures
            .MapMethods("/index.json", ReadMethods, (HttpContext http) => Index(http, certificates))
            .WithMetadata(
                new NuGetResourceMetadata(
                    "RepositorySignatures/4.7.0",
                    Path + "/index.json",
                    RequiresHttps: true
                ),
                new NuGetResourceMetadata(
                    "RepositorySignatures/4.9.0",
                    Path + "/index.json",
                    RequiresHttps: true
                ),
                new NuGetResourceMetadata(
                    "RepositorySignatures/5.0.0",
                    Path + "/index.json",
                    RequiresHttps: true
                )
            );
        signatures.MapMethods(
            "/certificates/{fingerprint}.crt",
            ReadMethods,
            IResult (HttpContext http, string fingerprint) =>
                http.Request.IsHttps
                && certificates.Entries.TryGetValue(fingerprint, out var certificate)
                    ? TypedResults.Bytes(certificate.Der, "application/pkix-cert")
                    : TypedResults.NotFound()
        );
    }

    private static IResult Index(HttpContext http, RepositoryCertificates certificates)
    {
        if (!http.Request.IsHttps)
            return TypedResults.NotFound();
        if (HttpMethods.IsHead(http.Request.Method))
        {
            http.Response.ContentType = "application/json; charset=utf-8";
            return TypedResults.Ok();
        }

        string host = http.HostUrl();
        var signingCertificates = certificates.Entries.Select(entry => new
        {
            ContentUrl = $"{host}{Path}/certificates/{entry.Key}.crt",
            Fingerprints = new Dictionary<string, string>
            {
                ["2.16.840.1.101.3.4.2.1"] = entry.Key,
            },
            entry.Value.Subject,
            entry.Value.Issuer,
            entry.Value.NotBefore,
            entry.Value.NotAfter,
        });
        return TypedResults.Ok(
            new { AllRepositorySigned = false, SigningCertificates = signingCertificates }
        );
    }
}
