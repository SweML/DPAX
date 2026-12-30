using System.Text.Json.Serialization;

namespace Dpax.NuGet.Dtos;

public sealed record RegistrationLeafDto(
    [property: JsonPropertyName("@id")] string Url,
    bool Listed,
    DateTimeOffset Published,
    string Registration,
    string PackageContent,
    CatalogEntryDto CatalogEntry
);
