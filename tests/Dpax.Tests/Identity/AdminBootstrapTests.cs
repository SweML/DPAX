using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Dpax.Tests.Identity;

public sealed class AdminBootstrapTests
{
    [Fact]
    public async Task ContainerStartup_LogsOnceAndRejectsAnEmailCollision()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString =
            $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var database = new SqliteConnection(connectionString);
        await database.OpenAsync(ct);

        using var credentialsLog = new BootstrapCredentialsLog();
        const string replacementPassword = "Replacement-test1!";
        using var root = new WebApplicationFactory<Program>();
        using (var first = CreateFactory())
        using (var client = CreateHttpsClient(first))
        {
            var (email, password) = Assert.Single(credentialsLog.Credentials);
            Assert.Equal("admin@dpax.invalid", email);

            using var login = await client.PostAsJsonAsync(
                "/identity/login?useCookies=true",
                new { email, password },
                ct
            );
            login.EnsureSuccessStatusCode();

            using var change = await client.PostAsJsonAsync(
                "/identity/manage/info",
                new
                {
                    oldPassword = password,
                    newPassword = replacementPassword,
                },
                ct
            );
            change.EnsureSuccessStatusCode();
        }

        using var restart = CreateFactory();
        using var restartedClient = CreateHttpsClient(restart);
        var credentials = Assert.Single(credentialsLog.Credentials);
        using var restartedLogin = await restartedClient.PostAsJsonAsync(
            "/identity/login?useCookies=true",
            new { credentials.Email, Password = replacementPassword },
            ct
        );
        restartedLogin.EnsureSuccessStatusCode();

        await using var scope = restart.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<
            UserManager<IdentityUser>
        >();
        var admin = Assert.Single(await users.GetUsersInRoleAsync("Admin"));
        Assert.True(
            (await users.RemoveFromRoleAsync(admin, "Admin")).Succeeded
        );

        using var collision = CreateFactory();
        var error = Assert.Throws<InvalidOperationException>(() =>
            _ = collision.Services
        );
        Assert.Equal(
            "The bootstrap admin email is already in use.",
            error.Message
        );
        Assert.Single(credentialsLog.Credentials);

        WebApplicationFactory<Program> CreateFactory() =>
            root.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Dpax", connectionString);
                builder.ConfigureAppConfiguration(
                    (_, configuration) =>
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?>
                            {
                                ["AdminBootstrap:Email"] = "",
                                ["AdminBootstrap:Password"] = "",
                                ["AdminBootstrap:GeneratePassword"] = "true",
                            }
                        )
                );
                builder.ConfigureLogging(logging =>
                    logging.ClearProviders().AddProvider(credentialsLog)
                );
            });
    }

    [Fact]
    public async Task Startup_CreatesOnlyTheFirstConfiguredAdmin()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString =
            $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var database = new SqliteConnection(connectionString);
        await database.OpenAsync(ct);

        const string email = "admin@example.test";
        const string password = "Bootstrap-test1!";
        using (var first = CreateFactory(email))
        using (
            var client = first.CreateClient(
                new() { BaseAddress = new Uri("https://localhost") }
            )
        )
        {
            using var login = await client.PostAsJsonAsync(
                "/identity/login?useCookies=true",
                new { email, password },
                ct
            );
            login.EnsureSuccessStatusCode();
        }

        const string secondEmail = "another-admin@example.test";
        using var restart = CreateFactory(secondEmail);
        await using var scope = restart.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<
            UserManager<IdentityUser>
        >();
        var admin = Assert.Single(await users.GetUsersInRoleAsync("Admin"));
        Assert.Equal(email, admin.Email);
        Assert.Null(await users.FindByNameAsync(secondEmail));

        WebApplicationFactory<Program> CreateFactory(string adminEmail) =>
            new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Dpax", connectionString);
                builder.ConfigureAppConfiguration(
                    (_, configuration) =>
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?>
                            {
                                ["AdminBootstrap:Email"] = adminEmail,
                                ["AdminBootstrap:Password"] = password,
                                ["AdminBootstrap:GeneratePassword"] = "false",
                            }
                        )
                );
            });
    }

    private static HttpClient CreateHttpsClient(
        WebApplicationFactory<Program> factory
    ) =>
        factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );

    private sealed class BootstrapCredentialsLog : ILoggerProvider, ILogger
    {
        public List<(string Email, string Password)> Credentials { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel == LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (
                state is not IReadOnlyList<KeyValuePair<string, object?>> fields
            )
                return;

            var email = fields
                .FirstOrDefault(field => field.Key == "BootstrapEmail")
                .Value;
            var password = fields
                .FirstOrDefault(field => field.Key == "BootstrapPassword")
                .Value;
            if (email is string address && password is string secret)
                Credentials.Add((address, secret));
        }

        public void Dispose() { }
    }
}
