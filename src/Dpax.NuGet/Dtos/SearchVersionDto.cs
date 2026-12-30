using System.Text.Json.Serialization;

namespace Dpax.NuGet.Dtos;

public sealed record SearchVersionDto
{
    [JsonPropertyName("@id")]
    public required string Id { get; init; }

    public required string Version { get; init; }

    public long Downloads { get; init; }
}
