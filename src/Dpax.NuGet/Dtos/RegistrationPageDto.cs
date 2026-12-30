using System.Text.Json.Serialization;

namespace Dpax.NuGet.Dtos;

public sealed record RegistrationPageDto(
    [property: JsonPropertyName("@id")] string Url,
    int Count,
    string Lower,
    string Upper,
    IReadOnlyList<RegistrationLeafDto> Items
);
