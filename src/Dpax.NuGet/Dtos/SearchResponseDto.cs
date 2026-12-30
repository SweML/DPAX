namespace Dpax.NuGet.Dtos;

public record SearchResponseDto
{
    public int TotalHits { get; init; } = 0;
    public List<SearchResultDto> Data { get; init; } = [];
}
