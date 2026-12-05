using System.Net;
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
