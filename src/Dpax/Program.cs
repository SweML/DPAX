using Dpax.Endpoints;
using Dpax.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddSingleton<IdentificationMiddleware>();
builder.Services.AddSingleton<ServiceIndexService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseMiddleware<IdentificationMiddleware>();

app.MapNuGetEndpoints();

app.Run();
