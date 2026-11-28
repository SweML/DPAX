using Dpax.Dtos;

namespace Dpax.Endpoints;

public static class NuGetHandlers
{
    internal static async Task<IResult> ServiceIndex()
    {
        var serviceIndex = new ServiceIndexDto()
        {
            Version = "3.0.0",
            Resources = new List<IndexResourceDto>()
            {
                new IndexResourceDto()
                {
                    Id = "https://localhost:7181/v3/search",
                    Type = "SearchQueryService",
                    Comment = "Query endpoint of NuGet Search service (primary)",
                },
                new IndexResourceDto()
                {
                    Id = "https://localhost:7181/v3/search",
                    Type = "SearchQueryService/3.0.0-beta",
                    Comment = "Query endpoint of NuGet Search service (primary)",
                },
                new IndexResourceDto()
                {
                    Id = "https://localhost:7181/v3/search",
                    Type = "SearchQueryService/3.0.0-rc",
                    Comment = "Query endpoint of NuGet Search service (primary)",
                },
                new IndexResourceDto()
                {
                    Id = "https://localhost:7181/v3/search",
                    Type = "SearchQueryService/3.5.0",
                    Comment = "Query endpoint of NuGet Search service (primary)",
                },
            },
        };
        return TypedResults.Ok(serviceIndex);
    }

    internal static async Task<IResult> Search([AsParameters] SearchRequestDto searchRequestDto)
    {
        if (searchRequestDto.Q != null && searchRequestDto.Q.Contains("test"))
        {
            var data = new List<SearchResultDto>()
            {
                new SearchResultDto()
                {
                    Id = "TestPackage",
                    Version = "1.0.0",
                    Authors = ["Dpax"],
                },
            };

            return TypedResults.Ok(new SearchResponseDto() { TotalHits = data.Count, Data = data });
        }

        return TypedResults.Ok(new SearchResponseDto());
    }
}
