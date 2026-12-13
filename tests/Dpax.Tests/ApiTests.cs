using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Dpax.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dpax.Tests;

public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task RepositorySignatures_AdvertisesPublicCertificatesOnlyOverHttps()
    {
        var ct = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("Dpax.Certificates.");
        try
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(
                "CN=Dpax Test",
                rsa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1
            );
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            string path = Path.Combine(directory.FullName, "repository.cer");
            await File.WriteAllBytesAsync(path, certificate.RawData, ct);

            using var factory = _factory.WithWebHostBuilder(builder =>
                builder.UseSetting("RepositorySignatures:CertificateFiles:0", path)
            );
            using var http = factory.CreateClient(
                new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }
            );
            using var https = factory.CreateClient(
                new WebApplicationFactoryClientOptions
                {
                    BaseAddress = new Uri("https://localhost"),
                }
            );
            var insecureIndex = await http.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", ct);
            Assert.NotNull(insecureIndex);
            Assert.DoesNotContain(insecureIndex.Resources, resource =>
                resource.Type.StartsWith("RepositorySignatures/", StringComparison.Ordinal)
            );

            var secureIndex = await https.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", ct);
            Assert.NotNull(secureIndex);
            var signatures = secureIndex
                .Resources.Where(resource =>
                    resource.Type.StartsWith("RepositorySignatures/", StringComparison.Ordinal)
                )
                .ToArray();
            Assert.Equal(3, signatures.Length);
            string indexUrl = Assert.Single(signatures.Select(resource => resource.Id).Distinct());
            using var index = JsonDocument.Parse(await https.GetStringAsync(indexUrl, ct));
            Assert.False(index.RootElement.GetProperty("allRepositorySigned").GetBoolean());
            var signingCertificate = Assert.Single(
                index.RootElement.GetProperty("signingCertificates").EnumerateArray()
            );
            string fingerprint = Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
            Assert.Equal(
                fingerprint,
                signingCertificate
                    .GetProperty("fingerprints")
                    .GetProperty("2.16.840.1.101.3.4.2.1")
                    .GetString()
            );
            Assert.Equal(
                certificate.RawData,
                await https.GetByteArrayAsync(
                    signingCertificate.GetProperty("contentUrl").GetString(),
                    ct
                )
            );
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ServiceIndex_ReturnsEndpoints()
    {
        var response = await _client.GetAsync(
            "/v3/index.json",
            TestContext.Current.CancellationToken
        );

        var content = await response.Content.ReadAsStringAsync(
            TestContext.Current.CancellationToken
        );

        var serviceIndex = JsonSerializer.Deserialize<ServiceIndexDto>(
            content,
            JsonSerializerOptions.Web
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(serviceIndex);
        Assert.Equal("3.0.0", serviceIndex.Version);
        Assert.NotEmpty(serviceIndex.Resources);
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "RegistrationsBaseUrl/3.6.0"
            && resource.Id.EndsWith("/v3/registration/", StringComparison.Ordinal)
        );
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "PackageBaseAddress/3.0.0"
            && resource.Id.EndsWith("/v3/flatcontainer/", StringComparison.Ordinal)
        );
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "SearchQueryService"
            && resource.Id.EndsWith("/v3/search", StringComparison.Ordinal)
        );
        Assert.All(
            new[]
            {
                "SearchAutocompleteService",
                "SearchAutocompleteService/3.0.0-beta",
                "SearchAutocompleteService/3.0.0-rc",
                "SearchAutocompleteService/3.5.0",
            },
            type =>
                Assert.Contains(serviceIndex.Resources, resource =>
                    resource.Type == type
                    && resource.Id.EndsWith("/v3/autocomplete", StringComparison.Ordinal)
                )
        );
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "PackagePublish/2.0.0"
            && resource.Id.EndsWith("/v3/package", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(serviceIndex.Resources, resource =>
            resource.Type.StartsWith("PackageDetailsUriTemplate", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(serviceIndex.Resources, resource =>
            resource.Type.StartsWith("ReportAbuseUriTemplate", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(serviceIndex.Resources, resource =>
            resource.Type == "VulnerabilityInfo/6.7.0"
        );
    }

    [Fact]
    public async Task ServiceIndex_ExposesConfiguredVulnerabilitySnapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("Dpax.Advisories.");
        try
        {
            string path = Path.Combine(directory.FullName, "advisories.json");
            await File.WriteAllTextAsync(
                path,
                """
                {
                  "Example": [
                    { "url": "https://example.test/1", "severity": 1, "versions": "[1.0.0, 2.0.0)" },
                    { "url": "https://example.test/2", "severity": 2, "versions": "[2.0.0, )" }
                  ]
                }
                """,
                ct
            );
            using var factory = _factory.WithWebHostBuilder(builder =>
                builder.UseSetting("VulnerabilityInfo:AdvisoryFile", path)
            );
            using var client = factory.CreateClient();
            var serviceIndex = await client.GetFromJsonAsync<ServiceIndexDto>("/v3/index.json", ct);
            Assert.NotNull(serviceIndex);
            var resource = Assert.Single(serviceIndex.Resources, resource =>
                resource.Type == "VulnerabilityInfo/6.7.0"
            );
            using var index = JsonDocument.Parse(await client.GetStringAsync(resource.Id, ct));
            var entry = Assert.Single(index.RootElement.EnumerateArray());
            Assert.Equal("base", entry.GetProperty("@name").GetString());
            Assert.True(entry.GetProperty("@updated").TryGetDateTimeOffset(out _));

            var pageUrl = new Uri(entry.GetProperty("@id").GetString()!, UriKind.Absolute);
            using var page = JsonDocument.Parse(await client.GetStringAsync(pageUrl, ct));
            var advisories = page.RootElement.GetProperty("example").EnumerateArray().ToArray();
            Assert.Equal(
                new[] { 2, 1 },
                advisories.Select(advisory => advisory.GetProperty("severity").GetInt32())
            );
            Assert.Equal("[2.0.0, )", advisories[0].GetProperty("versions").GetString());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ServiceIndex_PreservesConfiguredWebLinkTemplates()
    {
        const string details = "https://packages.example.test/{id}/{version}";
        const string report = "https://packages.example.test/{id}/{version}/report";
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FeedLinks:PackageDetails", details);
            builder.UseSetting("FeedLinks:ReportAbuse", report);
        });
        using var client = factory.CreateClient();
        var result = await client.GetFromJsonAsync<ServiceIndexDto>(
            "/v3/index.json",
            TestContext.Current.CancellationToken
        );
        Assert.NotNull(result);
        Assert.Equal(
            details,
            Assert
                .Single(result.Resources, resource =>
                    resource.Type == "PackageDetailsUriTemplate/5.1.0"
                )
                .Id
        );
        Assert.Equal(
            report,
            Assert
                .Single(result.Resources, resource =>
                    resource.Type == "ReportAbuseUriTemplate/3.0.0-beta"
                )
                .Id
        );
        Assert.Equal(
            report,
            Assert
                .Single(result.Resources, resource =>
                    resource.Type == "ReportAbuseUriTemplate/3.0.0-rc"
                )
                .Id
        );
    }
}
