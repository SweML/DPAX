namespace Dpax.Features.ApiKeys.Dtos;

public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);
