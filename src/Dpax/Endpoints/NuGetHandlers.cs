using System.Diagnostics.CodeAnalysis;
using Dpax.Dtos;
using Dpax.Extensions;
using Dpax.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Dpax.Endpoints;

public static class NuGetHandlers
{
    internal static IResult ServiceIndex(
        HttpContext httpContext,
        ServiceIndexService serviceIndexService
    )
    {
        var hostUrl = httpContext.HostUrl();

        var resources = serviceIndexService.IndexResources(hostUrl);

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

    internal static async Task<IResult> PublishPackage(
        HttpRequest request,
        PackageService packageService,
        CancellationToken ct
    )
    {
        if (!RequestHasMultiPartFormData(request, out var contentType))
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;

        if (string.IsNullOrWhiteSpace(boundary))
        {
            return Results.BadRequest("Missing multipart boundary.");
        }

        var multipartReader = new MultipartReader(boundary, request.Body);
        var packageSection = await multipartReader.ReadNextSectionAsync(ct);

        if (packageSection is null)
        {
            return Results.BadRequest("Missing package.");
        }

        await packageService.UploadPackage(packageSection.Body, ct);

        return Results.StatusCode(StatusCodes.Status201Created);
    }

    private static bool RequestHasMultiPartFormData(
        HttpRequest request,
        [NotNullWhen(true)] out MediaTypeHeaderValue? contentType
    )
    {
        return MediaTypeHeaderValue.TryParse(request.ContentType, out contentType)
            && string.Equals(
                contentType.MediaType.Value,
                "multipart/form-data",
                StringComparison.OrdinalIgnoreCase
            );
    }
}
