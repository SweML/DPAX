using System.Text.Json.Serialization;

namespace Dpax.Dtos;

public sealed record AutocompleteResponseDto(
    IReadOnlyList<string> Data,
    [property: JsonIgnore(
        Condition = JsonIgnoreCondition.WhenWritingNull
    )]
        int? TotalHits = null
);
