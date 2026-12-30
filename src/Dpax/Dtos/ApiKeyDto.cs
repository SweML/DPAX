namespace Dpax.Dtos;

public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    bool CanWrite,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);

public sealed record CreateApiKeyRequest(
    string Name,
    bool CanWrite,
    int TtlDays
);

public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);
