namespace Dpax.Dtos;

public record ServiceIndexDto
{
    public required string Version { get; init; }
    public List<IndexResourceDto> Resources { get; init; } = [];
}
