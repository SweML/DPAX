namespace Dpax.Features.ApiKeys.Dtos;

public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    bool CanWrite,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);
