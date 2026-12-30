using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace Dpax.Tests.Users;

public sealed class UserManagementTests
{
    [Fact]
    public async Task OnlyAdminsCanRegisterAndListAccounts()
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
        const string users = "/api/users";
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync(users, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.PostAsJsonAsync(register, member, ct)).StatusCode
        );
        (
            await client.PostAsJsonAsync(login, admin, ct)
        ).EnsureSuccessStatusCode();
        (
            await client.PostAsJsonAsync(register, member, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync(register, member, ct)).StatusCode
        );
        (
            await other.PostAsJsonAsync(login, member, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.GetAsync(users, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await other.PostAsJsonAsync(
                    register,
                    new { email = "third@example.test", member.password },
                    ct
                )
            ).StatusCode
        );

        var accounts = await client.GetFromJsonAsync<JsonElement[]>(users, ct);
        Assert.NotNull(accounts);
        Assert.Equal(2, accounts.Length);
        foreach (var account in accounts)
        {
            Assert.Equal(7, account.EnumerateObject().Count());
            Assert.False(account.GetProperty("isDisabled").GetBoolean());
            Assert.True(
                account.GetProperty("createdAtUtc").GetDateTimeOffset()
                    <= account.GetProperty("lastLoginAtUtc").GetDateTimeOffset()
            );
            Assert.NotEmpty(account.GetProperty("id").GetString()!);
            Assert.Equal(
                account.GetProperty("email").GetString(),
                account.GetProperty("userName").GetString()
            );
        }
        Assert.Equal(admin.email, accounts[0].GetProperty("email").GetString());
        Assert.Equal(
            "Admin",
            Assert
                .Single(accounts[0].GetProperty("roles").EnumerateArray())
                .GetString()
        );
        Assert.Equal(
            member.email,
            accounts[1].GetProperty("email").GetString()
        );
        Assert.Empty(accounts[1].GetProperty("roles").EnumerateArray());
        var me = users + "/" + accounts[0].GetProperty("id").GetString();
        var path = users + "/" + accounts[1].GetProperty("id").GetString();
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.DeleteAsync(me, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await client.PatchAsJsonAsync(me, new { isAdmin = false }, ct)
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await client.PatchAsJsonAsync(me, new { isDisabled = true }, ct)
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.DeleteAsync(me, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await other.PatchAsJsonAsync(path, new { isAdmin = true }, ct)
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await other.PostAsJsonAsync(me + "/password", member, ct)
            ).StatusCode
        );
        (
            await client.PatchAsJsonAsync(path, new { isAdmin = true }, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync(users, ct)).StatusCode
        );
        (
            await other.PostAsJsonAsync(login, member, ct)
        ).EnsureSuccessStatusCode();
        (await other.GetAsync(users, ct)).EnsureSuccessStatusCode();
        using var bearer = factory.CreateClient(options);
        var token = await (
            await bearer.PostAsJsonAsync("/api/identity/login", member, ct)
        ).Content.ReadFromJsonAsync<JsonElement>(ct);
        bearer.DefaultRequestHeaders.Authorization = new(
            "Bearer",
            token.GetProperty("accessToken").GetString()
        );
        (await bearer.GetAsync(users, ct)).EnsureSuccessStatusCode();
        (
            await client.PatchAsJsonAsync(path, new { isAdmin = false }, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await bearer.GetAsync(users, ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync(users, ct)).StatusCode
        );
        (
            await other.PostAsJsonAsync(login, member, ct)
        ).EnsureSuccessStatusCode();
        (
            await client.PatchAsJsonAsync(path, new { isDisabled = true }, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync("/api/identity/me", ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.PostAsJsonAsync(login, member, ct)).StatusCode
        );
        (
            await client.PatchAsJsonAsync(path, new { isDisabled = false }, ct)
        ).EnsureSuccessStatusCode();
        (
            await other.PostAsJsonAsync(login, member, ct)
        ).EnsureSuccessStatusCode();
        var replacement = new { member.email, password = "Changed-password3!" };
        (
            await client.PostAsJsonAsync(path + "/password", replacement, ct)
        ).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync("/api/identity/me", ct)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.PostAsJsonAsync(login, member, ct)).StatusCode
        );
        (
            await other.PostAsJsonAsync(login, replacement, ct)
        ).EnsureSuccessStatusCode();
        (await client.DeleteAsync(path, ct)).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await other.GetAsync("/api/identity/me", ct)).StatusCode
        );
        Assert.Single(
            (await client.GetFromJsonAsync<JsonElement[]>(users, ct))!
        );
    }
}
