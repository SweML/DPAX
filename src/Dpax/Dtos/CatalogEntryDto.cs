using System.Text.Json.Serialization;

namespace Dpax.Dtos;

public sealed record CatalogEntryDto(
    [property: JsonPropertyName("@id")] string Url,
    string Id,
    string Version,
    string Authors,
    string Description,
    string? Title,
    string? Tags,
    string? ProjectUrl,
    bool Listed,
    DateTimeOffset Published,
    IReadOnlyList<RegistrationDependencyGroupDto> DependencyGroups,
    string? IconUrl,
    string? LicenseUrl,
    string? LicenseExpression,
    IReadOnlyList<RegistrationVulnerabilityDto> Vulnerabilities
);
