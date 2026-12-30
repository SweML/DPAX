using Dpax.Endpoints;
using Dpax.Endpoints.Packages;
using Dpax.Extensions;
using Dpax.Features.ApiKeys;
using Dpax.Features.Users;
using Dpax.Identity;
using Dpax.NuGet;
using Dpax.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(ApiDocumentation.Configure);

builder.Services.AddDpax();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<GzipCompressionProvider>();
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<DpaxDbContext>();
    await database.Database.MigrateAsync();
    await AdminBootstrap.SeedAsync(
        scope.ServiceProvider,
        app.Configuration,
        app.Logger,
        app.Lifetime.ApplicationStopping
    );
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.UseMiddleware<IdentificationMiddleware>();
}

app.UseForwardedHeaders(
    new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedProto,
    }
);
app.UsePathBase("/api");
app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseAuthorization();

app.MapNuGetEndpoints<FeedAuthorizationFilter>();
app.MapIdentityEndpoints();
app.MapUserEndpoints();
app.MapApiKeyEndpoints();
app.MapPackageEndpoints();

app.Run();
