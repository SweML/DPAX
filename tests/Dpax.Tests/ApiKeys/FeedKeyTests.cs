using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace Dpax.Tests.ApiKeys;

public sealed class FeedKeyTests
{
    [Fact]
    public async Task AdminKeysAreScopedExpiringAndShownOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString =
            $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var database = new SqliteConnection(connectionString);
        await database.OpenAsync(ct);
        var admin = new
        {
            email = "admin@example.test",
            password = "Test-password1!",
        };
        var member = new
        {
            email = "member@example.test",
            password = "Other-password2!",
        };
        using var root = new WebApplicationFactory<Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Dpax", connectionString);
            builder.ConfigureAppConfiguration(
                (_, config) =>
                    config.AddInMemoryCollection(
                        new Dictionary<string, string?>
                        {
                            ["Publishing:RequireReadKey"] = "true",
                            ["Publishing:ApiKey"] = "",
                            ["AdminBootstrap:Email"] = admin.email,
                            ["AdminBootstrap:Password"] = admin.password,
                            ["AdminBootstrap:GeneratePassword"] = "false",
                        }
                    )
            );
        });
        var options = new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        };
        using var client = factory.CreateClient(options);
        using var other = factory.CreateClient(options);
        const string login = "/api/identity/login?useCookies=true";
        const string register = "/api/identity/register";

        const string keys = "/api/api-keys";
        const string read = "/v3/index.json";
        const string write = "/v3/package/example/1.0.0";
        const string header = "X-NuGet-ApiKey";
        using var feed = factory.CreateClient(options);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(keys, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(read, ct)).StatusCode
        );
        (
            await client.PostAsJsonAsync(login, admin, ct)
        ).EnsureSuccessStatusCode();
        (
            await client.PostAsJsonAsync(register, member, ct)
        ).EnsureSuccessStatusCode();
        (
            await other.PostAsJsonAsync(login, member, ct)
        ).EnsureSuccessStatusCode();
        var readRequest = new
        {
            name = "Restore",
            canWrite = false,
            ttlDays = 7,
        };
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.GetAsync(keys, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.PostAsJsonAsync(keys, readRequest, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await client.PostAsJsonAsync(
                    keys,
                    new
                    {
                        name = "invalid",
                        ttlDays = 0,
                        canWrite = true,
                    },
                    ct
                )
            ).StatusCode
        );
        var created = await client.PostAsJsonAsync(keys, readRequest, ct);
        created.EnsureSuccessStatusCode();
        Assert.True(created.Headers.CacheControl?.NoStore);
        var data = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var secret = data.GetProperty("secret").GetString()!;
        var key = data.GetProperty("key");
        var id = key.GetProperty("id").GetGuid();
        Assert.Equal(
            TimeSpan.FromDays(7),
            key.GetProperty("expiresAtUtc").GetDateTimeOffset()
                - key.GetProperty("createdAtUtc").GetDateTimeOffset()
        );
        var listing = await client.GetStringAsync(keys, ct);
        Assert.DoesNotContain(secret, listing);
        Assert.DoesNotContain(
            "digest",
            listing,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("Restore", listing);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.DeleteAsync(keys + "/" + id, ct)).StatusCode
        );
        feed.DefaultRequestHeaders.Authorization = new(
            "Basic",
            Convert.ToBase64String(
                System.Text.Encoding.UTF8.GetBytes("nuget:" + secret)
            )
        );
        (await feed.GetAsync(read, ct)).EnsureSuccessStatusCode();
        feed.DefaultRequestHeaders.Authorization = null;
        feed.DefaultRequestHeaders.Add(header, secret);
        (await feed.GetAsync(read, ct)).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await feed.DeleteAsync(write, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(keys, ct)).StatusCode
        );
        (
            await client.DeleteAsync(keys + "/" + id, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(read, ct)).StatusCode
        );
        var writer = await client.PostAsJsonAsync(
            keys,
            new
            {
                name = "Build",
                canWrite = true,
                ttlDays = 1,
            },
            ct
        );
        var writeSecret = (
            await writer.Content.ReadFromJsonAsync<JsonElement>(ct)
        )
            .GetProperty("secret")
            .GetString()!;
        feed.DefaultRequestHeaders.Remove(header);
        feed.DefaultRequestHeaders.Add(header, writeSecret);
        (await feed.GetAsync(read, ct)).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await feed.DeleteAsync(write, ct)).StatusCode
        );
        await using var expire = database.CreateCommand();
        expire.CommandText = "UPDATE FeedKeys SET ExpiresAtUtc = 0";
        Assert.Equal(1, await expire.ExecuteNonQueryAsync(ct));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(read, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.DeleteAsync(write, ct)).StatusCode
        );
    }
}
