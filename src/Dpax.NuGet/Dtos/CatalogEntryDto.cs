using System.Text.Json.Serialization;

namespace Dpax.NuGet.Dtos;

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
    DateTimeOffset Published
);
