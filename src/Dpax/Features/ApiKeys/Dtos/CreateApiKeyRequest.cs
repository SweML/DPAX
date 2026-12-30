namespace Dpax.Features.ApiKeys.Dtos;

public sealed record CreateApiKeyRequest(
    string Name,
    bool CanWrite,
    int TtlDays
);
