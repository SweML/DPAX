using System.Net;
using System.Text.Json;
using Dpax.NuGet.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dpax.Tests.Hosting;

public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task IdentityRegister_WithoutCredentials_ReturnsUnauthorized()
    {
        using var response = await _client.PostAsJsonAsync(
            "/api/identity/register",
            new { email = "", password = "" },
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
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
            && resource.Id.EndsWith(
                "/v3/registration/",
                StringComparison.Ordinal
            )
        );
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "PackageBaseAddress/3.0.0"
            && resource.Id.EndsWith(
                "/v3/flatcontainer/",
                StringComparison.Ordinal
            )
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
                    && resource.Id.EndsWith(
                        "/v3/autocomplete",
                        StringComparison.Ordinal
                    )
                )
        );
        Assert.Contains(serviceIndex.Resources, resource =>
            resource.Type == "PackagePublish/2.0.0"
            && resource.Id.EndsWith("/v3/package", StringComparison.Ordinal)
        );
    }
}
