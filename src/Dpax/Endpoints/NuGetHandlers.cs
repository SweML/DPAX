using Dpax.Dtos;
using Dpax.Extensions;

namespace Dpax.Endpoints;

public static class NuGetHandlers
{
    internal static IResult ServiceIndex(
        HttpContext httpContext,
        EndpointDataSource endpointDataSource
    )
    {
        var hostUrl = httpContext.HostUrl();

        var resources = endpointDataSource
            .Endpoints.SelectMany(endpoint =>
                endpoint.Metadata.GetOrderedMetadata<NuGetResourceMetadata>()
            )
            .Distinct()
            .Select(metadata => new IndexResourceDto()
            {
                Id = $"{hostUrl}{metadata.RelativePath}",
                Type = metadata.ResourceType,
                Comment = metadata.Comment,
            })
            .ToList();

        var serviceIndex = new ServiceIndexDto() { Version = "3.0.0", Resources = resources };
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
