using System.Security.Cryptography;
using Dpax.Dtos;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Dpax.Endpoints.ApiKeys;

public static class ApiKeyHandlers
{
    internal static Task<List<ApiKeyDto>> ListAsync(
        DpaxDbContext db,
        CancellationToken ct
    ) =>
        db
            .FeedKeys.OrderByDescending(key => key.CreatedAtUtc)
            .Select(key => new ApiKeyDto(
                key.Id,
                key.Name,
                key.CanWrite,
                key.CreatedAtUtc,
                key.ExpiresAtUtc
            ))
            .ToListAsync(ct);

    internal static async Task<
        Results<Ok<CreatedApiKeyDto>, BadRequest<string>>
    > CreateAsync(
        CreateApiKeyRequest request,
        DpaxDbContext db,
        HttpResponse response,
        CancellationToken ct
    )
    {
        if (
            string.IsNullOrWhiteSpace(request.Name)
            || request.Name.Trim().Length > 100
        )
            return TypedResults.BadRequest("Enter a name of 1–100 characters.");
        if (request.TtlDays is < 1 or > 365)
            return TypedResults.BadRequest("Enter a lifetime of 1–365 days.");
        var now = DateTimeOffset.UtcNow;
        var secret = "dpax_" + RandomNumberGenerator.GetHexString(64);
        var key = new FeedKey
        {
            Name = request.Name.Trim(),
            Digest = FeedKey.Hash(secret),
            CanWrite = request.CanWrite,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(request.TtlDays),
        };
        db.FeedKeys.Add(key);
        await db.SaveChangesAsync(ct);
        response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(
            new CreatedApiKeyDto(
                new ApiKeyDto(
                    key.Id,
                    key.Name,
                    key.CanWrite,
                    key.CreatedAtUtc,
                    key.ExpiresAtUtc
                ),
                secret
            )
        );
    }

    internal static async Task<Results<NoContent, NotFound>> RevokeAsync(
        Guid id,
        DpaxDbContext db,
        CancellationToken ct
    ) =>
        await db.FeedKeys.Where(key => key.Id == id).ExecuteDeleteAsync(ct) > 0
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
}
