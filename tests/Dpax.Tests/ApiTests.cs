using System.Net;
using System.Text.Json;
using Dpax.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dpax.Tests;

public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Test1()
    {
        var response = await _client.GetAsync(
            "/weatherforecast",
            TestContext.Current.CancellationToken
        );
        response.EnsureSuccessStatusCode();
        Assert.True(true);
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
    }
}
