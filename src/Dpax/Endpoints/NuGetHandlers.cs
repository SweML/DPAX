using System.Diagnostics.CodeAnalysis;
using Dpax.Dtos;
using Dpax.Extensions;
using Dpax.Results;
using Dpax.Services;
using Dpax.Services.Package;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using HttpResults = Microsoft.AspNetCore.Http.Results;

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
            return HttpResults.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;

        if (string.IsNullOrWhiteSpace(boundary))
        {
            return HttpResults.BadRequest("Missing multipart boundary.");
        }

        var multipartReader = new MultipartReader(boundary, request.Body);
        MultipartSection? packageSection;
        try
        {
            packageSection = await multipartReader.ReadNextSectionAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return HttpResults.BadRequest("Invalid multipart request.");
        }

        if (packageSection is null)
        {
            return HttpResults.BadRequest("Missing package.");
        }

        // Classify errors from reading the HTTP body separately from storage I/O errors.
        using var packageStream = new PackageUploadStream(packageSection.Body);
        Result<PackageIdentity, PublishError> result;
        try
        {
            result = await packageService.UploadPackage(packageStream, ct);
        }
        catch (InvalidDataException)
        {
            return HttpResults.BadRequest("Invalid multipart package content.");
        }

        return result switch
        {
            Success<PackageIdentity> => HttpResults.StatusCode(StatusCodes.Status201Created),
            Failure<PublishError> failure => failure.Error switch
            {
                InvalidPackage invalid => HttpResults.BadRequest(invalid.Message),
                PackageAlreadyExists duplicate => HttpResults.Conflict(
                    $"Package '{duplicate.Id}' version '{duplicate.Version}' already exists."),
            },
        };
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
