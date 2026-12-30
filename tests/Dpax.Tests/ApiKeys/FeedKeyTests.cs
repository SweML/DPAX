using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dpax.Features.ApiKeys.Dtos;
using Dpax.NuGet.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using static Dpax.Tests.Packages.PackageTestData;

namespace Dpax.Tests.ApiKeys;

public sealed class FeedKeyTests
{
    private const string KeysPath = "/api/api-keys";
    private const string ApiKeyHeader = "X-NuGet-ApiKey";
    private const string AdminEmail = "admin@example.test";
    private const string AdminPassword = "Test-password1!";

    [Fact]
    public async Task AdminKeysAreScopedExpiringAndShownOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString =
            $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var database = new SqliteConnection(connectionString);
        await database.OpenAsync(ct);
        var member = new
        {
            email = "member@example.test",
            password = "Other-password2!",
        };
        using var root = new WebApplicationFactory<Program>();
        using var factory = CreatePrivateFeed(root, connectionString);
        using var client = CreateClient(factory);
        using var other = CreateClient(factory);
        const string login = "/api/identity/login?useCookies=true";
        const string register = "/api/identity/register";

        const string keys = KeysPath;
        const string read = "/v3/index.json";
        const string write = "/v3/package/example/1.0.0";
        const string header = ApiKeyHeader;
        using var feed = CreateClient(factory);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(keys, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await feed.GetAsync(read, ct)).StatusCode
        );
        await SignInAdminAsync(client, ct);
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
        await using var findDigest = database.CreateCommand();
        findDigest.CommandText = "SELECT Digest FROM FeedKeys";
        Assert.Equal(
            Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(secret))
            ),
            await findDigest.ExecuteScalarAsync(ct)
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
            Convert.ToBase64String(Encoding.UTF8.GetBytes("nuget:" + secret))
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

    [Fact]
    public async Task ManagedKeysAuthorizePublishingListingAndRestoringPackages()
    {
        const string uploadPath = "/v3/package";
        const string listingPath = "/v3/package/example/1.0.0";
        const string packagePath =
            "/v3/flatcontainer/example/1.0.0/example.1.0.0.nupkg";
        const string searchPath = "/v3/search?q=example";
        var ct = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory(
            "Dpax.FeedKeys.Tests."
        );
        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory.FullName, "feed.db"),
                Pooling = false,
            }.ToString();
            using var root = new WebApplicationFactory<Program>();
            using var factory = CreatePrivateFeed(
                root,
                connectionString,
                Path.Combine(directory.FullName, "packages")
            );
            using var admin = CreateClient(factory);
            using var anonymous = CreateClient(factory);
            using var reader = CreateClient(factory);
            using var writer = CreateClient(factory);
            await SignInAdminAsync(admin, ct);
            var readKey = await CreateKeyAsync(
                admin,
                "Restore",
                canWrite: false,
                ct
            );
            var writeKey = await CreateKeyAsync(
                admin,
                "Publish",
                canWrite: true,
                ct
            );
            reader.DefaultRequestHeaders.Add(ApiKeyHeader, readKey.Secret);
            writer.DefaultRequestHeaders.Add(ApiKeyHeader, writeKey.Secret);
            byte[] package = CreatePackage();
            using var unauthorizedUpload = CreateUpload(package);
            using var unauthorized = await anonymous.PutAsync(
                uploadPath,
                unauthorizedUpload,
                ct
            );
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

            using var forbiddenUpload = CreateUpload(package);
            using var forbidden = await reader.PutAsync(
                uploadPath,
                forbiddenUpload,
                ct
            );
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            using var authorizedUpload = CreateUpload(package);
            using var published = await writer.PutAsync(
                uploadPath,
                authorizedUpload,
                ct
            );
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);

            reader.DefaultRequestHeaders.Remove(ApiKeyHeader);
            reader.DefaultRequestHeaders.Authorization = new(
                "Basic",
                Convert.ToBase64String(
                    Encoding.UTF8.GetBytes("nuget:" + readKey.Secret)
                )
            );
            using var download = await reader.GetAsync(packagePath, ct);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.True(download.Headers.CacheControl?.Private);
            Assert.True(download.Headers.CacheControl?.NoStore);
            Assert.Equal(
                package,
                await download.Content.ReadAsByteArrayAsync(ct)
            );

            using var headRequest = new HttpRequestMessage(
                HttpMethod.Head,
                packagePath
            );
            using var head = await anonymous.SendAsync(headRequest, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, head.StatusCode);
            Assert.Contains(head.Headers.WwwAuthenticate, challenge =>
                challenge.Scheme == "Basic"
            );

            using var unlisted = await writer.DeleteAsync(listingPath, ct);
            Assert.Equal(HttpStatusCode.NoContent, unlisted.StatusCode);
            var hidden = await reader.GetFromJsonAsync<SearchResponseDto>(
                searchPath,
                ct
            );
            Assert.Empty(Assert.IsType<SearchResponseDto>(hidden).Data);

            using var relisted = await writer.PostAsync(listingPath, null, ct);
            Assert.Equal(HttpStatusCode.OK, relisted.StatusCode);
            var visible = await reader.GetFromJsonAsync<SearchResponseDto>(
                searchPath,
                ct
            );
            Assert.Equal(
                "Example",
                Assert.Single(Assert.IsType<SearchResponseDto>(visible).Data).Id
            );

            using var revoked = await admin.DeleteAsync(
                $"{KeysPath}/{writeKey.Key.Id}",
                ct
            );
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
            using var rejected = await writer.DeleteAsync(listingPath, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static WebApplicationFactory<Program> CreatePrivateFeed(
        WebApplicationFactory<Program> root,
        string connectionString,
        string? storageRoot = null
    ) =>
        root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Dpax", connectionString);
            if (storageRoot is not null)
                builder.UseSetting("Storage:RootPath", storageRoot);
            builder.ConfigureAppConfiguration(
                (_, config) =>
                    config.AddInMemoryCollection(
                        new Dictionary<string, string?>
                        {
                            ["Publishing:RequireReadKey"] = "true",
                            ["Publishing:ApiKey"] = "",
                            ["AdminBootstrap:Email"] = AdminEmail,
                            ["AdminBootstrap:Password"] = AdminPassword,
                            ["AdminBootstrap:GeneratePassword"] = "false",
                        }
                    )
            );
        });

    private static HttpClient CreateClient(
        WebApplicationFactory<Program> factory
    ) =>
        factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );

    private static async Task SignInAdminAsync(
        HttpClient client,
        CancellationToken ct
    )
    {
        using var response = await client.PostAsJsonAsync(
            "/api/identity/login?useCookies=true",
            new { email = AdminEmail, password = AdminPassword },
            ct
        );
        response.EnsureSuccessStatusCode();
    }

    private static async Task<CreatedApiKeyDto> CreateKeyAsync(
        HttpClient client,
        string name,
        bool canWrite,
        CancellationToken ct
    )
    {
        using var response = await client.PostAsJsonAsync(
            KeysPath,
            new CreateApiKeyRequest(name, canWrite, 7),
            ct
        );
        response.EnsureSuccessStatusCode();
        return Assert.IsType<CreatedApiKeyDto>(
            await response.Content.ReadFromJsonAsync<CreatedApiKeyDto>(ct)
        );
    }
}
