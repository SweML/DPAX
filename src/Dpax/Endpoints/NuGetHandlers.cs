using System.Diagnostics.CodeAnalysis;
using Dpax.Configuration;
using Dpax.Dtos;
using Dpax.Extensions;
using Dpax.IO;
using Dpax.Results;
using Dpax.Services;
using Dpax.Services.Package;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Dpax.Endpoints;

public static class NuGetHandlers
{
    internal static IResult ServiceIndex(
        HttpContext httpContext,
        ServiceIndexService serviceIndexService
    )
    {
        if (HttpMethods.IsHead(httpContext.Request.Method))
            return httpContext.JsonHead();

        var hostUrl = httpContext.HostUrl();

        var resources = serviceIndexService.IndexResources(hostUrl, httpContext.Request.IsHttps);

        var serviceIndex = new ServiceIndexDto() { Version = "3.0.0", Resources = resources };
        return TypedResults.Ok(serviceIndex);
    }

    internal static async Task<IResult> Search(
        [AsParameters] SearchRequestDto searchRequestDto,
        HttpContext http,
        SearchService searchService,
        CancellationToken ct
    )
    {
        if (searchRequestDto.Skip < 0 || searchRequestDto.Take <= 0)
        {
            return TypedResults.BadRequest("Skip must be non-negative and take must be positive.");
        }

        if (HttpMethods.IsHead(http.Request.Method))
            return http.JsonHead();

        var searchResponse = await searchService.SearchPackagesAsync(
            searchRequestDto,
            ct,
            http.HostUrl() + PackageReadEndpoints.RegistrationPath,
            http.HostUrl() + PackageReadEndpoints.ContentPath
        );

        return TypedResults.Ok(searchResponse);
    }

    internal static async Task<IResult> Autocomplete(
        [AsParameters] AutocompleteRequestDto request,
        HttpContext http,
        SearchService searchService,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(request.Id) && (request.Skip < 0 || request.Take <= 0))
        {
            return TypedResults.BadRequest("Skip must be non-negative and take must be positive.");
        }

        if (HttpMethods.IsHead(http.Request.Method))
            return http.JsonHead();

        return TypedResults.Ok(await searchService.AutocompleteAsync(request, ct));
    }

    internal static Task<IResult> PublishPackage(
        HttpRequest request,
        PackageService packageService,
        IOptions<PackageOptions> options,
        CancellationToken ct
    ) => PublishUploadAsync(request, packageService.UploadPackageAsync, options, ct);

    internal static Task<IResult> PublishSymbols(
        HttpRequest request,
        PackageService packageService,
        IOptions<PackageOptions> options,
        CancellationToken ct
    ) => PublishUploadAsync(request, packageService.UploadSymbolsAsync, options, ct);

    private static async Task<IResult> PublishUploadAsync(
        HttpRequest request,
        Func<Stream, CancellationToken, Task<Result<PackageIdentity, PublishError>>> upload,
        IOptions<PackageOptions> options,
        CancellationToken ct
    )
    {
        if (!RequestHasMultiPartFormData(request, out var contentType))
        {
            return TypedResults.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;

        if (string.IsNullOrWhiteSpace(boundary))
        {
            return TypedResults.BadRequest("Missing multipart boundary.");
        }

        var limits = options.Value;
        if (boundary.Length > limits.MaxBoundaryLength)
            return TypedResults.BadRequest(
                $"Multipart boundary exceeds {limits.MaxBoundaryLength} characters."
            );

        if (request.ContentLength > limits.MaxRequestBytes)
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);

        var requestSizeFeature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (requestSizeFeature is { IsReadOnly: false })
            requestSizeFeature.MaxRequestBodySize = limits.MaxRequestBytes;

        using var requestBody = new LimitedReadStream(request.Body, limits.MaxRequestBytes);
        var multipartReader = new MultipartReader(boundary, requestBody);
        MultipartSection? packageSection;
        try
        {
            packageSection = await multipartReader.ReadNextSectionAsync(ct);
        }
        catch (ReadLimitExceededException)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return TypedResults.BadRequest("Invalid multipart request.");
        }

        if (packageSection is null)
        {
            return TypedResults.BadRequest("Missing package.");
        }

        // Classify errors from reading the HTTP body separately from storage I/O errors.
        using var packageStream = new PackageUploadStream(packageSection.Body);
        Result<PackageIdentity, PublishError> result;
        try
        {
            result = await upload(packageStream, ct);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
        catch (InvalidDataException)
        {
            return TypedResults.BadRequest("Invalid multipart package content.");
        }

        return result switch
        {
            Success<PackageIdentity> => TypedResults.Created(),
            Failure<PublishError> failure => failure.Error switch
            {
                InvalidPackage invalid => TypedResults.BadRequest(invalid.Message),
                PackageAlreadyExists duplicate => TypedResults.Conflict(
                    $"Package '{duplicate.Id}' version '{duplicate.Version}' already exists."
                ),
                PackageTooLarge => TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge),
                PackageNotFound missing => TypedResults.NotFound(
                    $"Package '{missing.Id}' version '{missing.Version}' does not exist."
                ),
            },
        };
    }

    internal static Task<IResult> UnlistPackage(
        string id,
        string version,
        PackageService packageService,
        CancellationToken ct
    ) => SetPackageListingAsync(id, version, listed: false, packageService, ct);

    internal static Task<IResult> RelistPackage(
        string id,
        string version,
        PackageService packageService,
        CancellationToken ct
    ) => SetPackageListingAsync(id, version, listed: true, packageService, ct);

    private static async Task<IResult> SetPackageListingAsync(
        string id,
        string version,
        bool listed,
        PackageService packageService,
        CancellationToken ct
    )
    {
        if (
            PackageIdentityValidator.Validate(id, version) is not Success<PackageIdentity> valid
            || !await packageService.SetListingAsync(valid.Value, listed, ct)
        )
        {
            return TypedResults.NotFound();
        }

        return listed ? TypedResults.Ok() : TypedResults.NoContent();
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
