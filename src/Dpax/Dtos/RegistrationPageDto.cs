using System.Text.Json.Serialization;

namespace Dpax.Dtos;

public sealed record RegistrationPageDto(
    [property: JsonPropertyName("@id")] string Url,
    int Count,
    string Lower,
    string Upper,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<RegistrationLeafDto>? Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Parent = null
);
