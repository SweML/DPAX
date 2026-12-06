using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Endpoints;
using Microsoft.Extensions.Options;

namespace Dpax.Services;

public class ServiceIndexService(
    EndpointDataSource endpointDataSource,
    IOptions<FeedLinkOptions> feedLinks
)
{
    private readonly Lazy<NuGetResourceMetadata[]> _resources = new(() =>
        endpointDataSource
            .Endpoints.SelectMany(endpoint =>
                endpoint.Metadata.GetOrderedMetadata<NuGetResourceMetadata>()
            )
            .Distinct()
            .ToArray()
    );

    public List<IndexResourceDto> IndexResources(string hostUrl, bool isHttps)
    {
        var resources = _resources
            .Value.Where(resource => !resource.RequiresHttps || isHttps)
            .Select(resource => new IndexResourceDto()
            {
                Id = $"{hostUrl}{resource.RelativePath}",
                Type = resource.ResourceType,
                Comment = resource.Comment,
            })
            .ToList();

        var links = feedLinks.Value;
        if (!string.IsNullOrWhiteSpace(links.PackageDetails))
            resources.Add(
                new IndexResourceDto
                {
                    Id = links.PackageDetails.Trim(),
                    Type = "PackageDetailsUriTemplate/5.1.0",
                }
            );

        if (!string.IsNullOrWhiteSpace(links.ReportAbuse))
        {
            string url = links.ReportAbuse.Trim();
            resources.Add(
                new IndexResourceDto { Id = url, Type = "ReportAbuseUriTemplate/3.0.0-beta" }
            );
            resources.Add(
                new IndexResourceDto { Id = url, Type = "ReportAbuseUriTemplate/3.0.0-rc" }
            );
        }

        if (!string.IsNullOrWhiteSpace(links.OwnerDetails))
            resources.Add(
                new IndexResourceDto
                {
                    Id = links.OwnerDetails.Trim(),
                    Type = "OwnerDetailsUriTemplate/6.11.0",
                }
            );

        return resources;
    }
}
