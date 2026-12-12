using Dpax.Endpoints;
using Dpax.Extensions;
using Dpax.Persistence;
using Dpax.Services;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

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
    await scope
        .ServiceProvider.GetRequiredService<PackageService>()
        .BackfillPackageTypesAsync(default);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.UseMiddleware<IdentificationMiddleware>();

app.MapNuGetEndpoints();
app.MapGroup("/identity").MapIdentityApi<Microsoft.AspNetCore.Identity.IdentityUser>();

app.Run();
