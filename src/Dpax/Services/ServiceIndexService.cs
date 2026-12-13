using Dpax.Dtos;
using Dpax.Endpoints;

namespace Dpax.Services;

public class ServiceIndexService(EndpointDataSource endpointDataSource)
{
    private readonly Lazy<NuGetResourceMetadata[]> _resources = new(
        () =>
            endpointDataSource
                .Endpoints.SelectMany(endpoint =>
                    endpoint.Metadata.GetOrderedMetadata<NuGetResourceMetadata>()
                )
                .Distinct()
                .ToArray()
    );

    public List<IndexResourceDto> IndexResources(string hostUrl)
    {
        return _resources
            .Value.Select(resource => new IndexResourceDto()
            {
                Id = $"{hostUrl}{resource.RelativePath}",
                Type = resource.ResourceType,
                Comment = resource.Comment,
            })
            .ToList();
    }
}
