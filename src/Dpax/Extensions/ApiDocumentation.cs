using Dpax.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Dpax.Extensions;

internal static class ApiDocumentation
{
    internal static void Configure(OpenApiOptions options)
    {
        options.AddDocumentTransformer(
            (document, _, _) =>
            {
                document.Info.Title = "Dpax API";
                document.Info.Description =
                    "NuGet feed and account management.";
                DescribeHealthCheck(document);
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??=
                    new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["NuGetApiKey"] =
                    new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.ApiKey,
                        In = ParameterLocation.Header,
                        Name = PackageWriteAuthorizationFilter.ApiKeyHeader,
                    };
                document.Components.SecuritySchemes["IdentityCookie"] =
                    new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.ApiKey,
                        In = ParameterLocation.Cookie,
                        Name = ".AspNetCore.Identity.Application",
                    };
                document.Components.SecuritySchemes["IdentityBearer"] =
                    new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        Description =
                            "Access token returned by the Identity login or refresh endpoint.",
                    };
                return Task.CompletedTask;
            }
        );

        options.AddOperationTransformer(
            (operation, context, _) =>
            {
                var action = context.Description.ActionDescriptor;
                var method = context.Description.HttpMethod;
                if (
                    method == HttpMethods.Head
                    && operation.Responses is { } responses
                )
                {
                    foreach (
                        var response in responses.Values.OfType<OpenApiResponse>()
                    )
                        response.Content = null;
                }

                if (
                    action
                        .EndpointMetadata.OfType<NuGetResourceMetadata>()
                        .Any(resource =>
                            resource.ResourceType
                            == NuGetEndpoints.PublishResourceType
                        )
                )
                {
                    operation.Security =
                    [
                        RequireScheme("NuGetApiKey", context.Document),
                    ];
                    if (method == HttpMethods.Put)
                        DescribePackageUpload(operation);
                }

                if (
                    context.Description.RelativePath is { } path
                    && path.StartsWith("identity/", StringComparison.Ordinal)
                )
                {
                    DescribeIdentity(operation, method, path);
                    if (action.EndpointMetadata.OfType<IAuthorizeData>().Any())
                    {
                        operation.Security =
                        [
                            RequireScheme("IdentityCookie", context.Document),
                            RequireScheme("IdentityBearer", context.Document),
                        ];
                        operation.Responses?.TryAdd(
                            "401",
                            new OpenApiResponse
                            {
                                Description = "Authentication required.",
                            }
                        );
                    }
                }

                return Task.CompletedTask;
            }
        );
    }

    private static OpenApiSecurityRequirement RequireScheme(
        string name,
        OpenApiDocument? document
    ) => new() { [new OpenApiSecuritySchemeReference(name, document)] = [] };

    private static void DescribeHealthCheck(OpenApiDocument document)
    {
        // MapHealthChecks uses middleware and has no API Explorer description.
        var path = new OpenApiPathItem();
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head })
        {
            path.AddOperation(
                method,
                new OpenApiOperation
                {
                    Summary = "Check application health",
                    Description = "Returns the application's health status.",
                    Responses = new OpenApiResponses
                    {
                        ["200"] = HealthResponse(
                            "Healthy or degraded.",
                            method
                        ),
                        ["503"] = HealthResponse("Unhealthy.", method),
                    },
                }
            );
        }

        document.Paths["/"] = path;
    }

    private static OpenApiResponse HealthResponse(
        string description,
        HttpMethod method
    ) =>
        new()
        {
            Description = description,
            Content =
                method == HttpMethod.Get
                    ? new Dictionary<string, IOpenApiMediaType>
                    {
                        ["text/plain"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                            },
                        },
                    }
                    : null,
        };

    private static void DescribePackageUpload(OpenApiOperation operation)
    {
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, IOpenApiMediaType>
            {
                ["multipart/form-data"] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Required = new HashSet<string> { "package" },
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["package"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary",
                                Description =
                                    "The .nupkg archive in the first multipart section.",
                            },
                        },
                    },
                },
            },
        };
    }

    private static void DescribeIdentity(
        OpenApiOperation operation,
        string? method,
        string path
    )
    {
        // ASP.NET Core supplies the request and response schemas for MapIdentityApi.
        (var summary, var description) = (method, path) switch
        {
            ("POST", "identity/register") => (
                "Register an account",
                "Creates an account using an email address and password."
            ),
            ("POST", "identity/login") => (
                "Sign in",
                "Returns access and refresh tokens by default. Set useCookies for a persistent cookie or useSessionCookies for a session cookie."
            ),
            ("POST", "identity/refresh") => (
                "Refresh an access token",
                "Exchanges a valid refresh token for a new access and refresh token pair."
            ),
            ("GET", "identity/confirmEmail") => (
                "Confirm an email address",
                "Redeems the confirmation code sent to the user's email address."
            ),
            ("POST", "identity/resendConfirmationEmail") => (
                "Resend email confirmation",
                "Requests another confirmation email for an eligible account."
            ),
            ("POST", "identity/forgotPassword") => (
                "Request a password reset",
                "Requests a reset code for a confirmed email address."
            ),
            ("POST", "identity/resetPassword") => (
                "Reset a password",
                "Uses the emailed reset code to set a new password."
            ),
            ("POST", "identity/manage/2fa") => (
                "Manage two-factor authentication",
                "Gets or updates the current user's two-factor settings and recovery codes."
            ),
            ("GET", "identity/manage/info") => (
                "Get account information",
                "Returns the current user's email address and confirmation status."
            ),
            ("POST", "identity/manage/info") => (
                "Update account information",
                "Requests an email change or changes the current user's password."
            ),
            _ => (null, null),
        };
        operation.Summary ??= summary;
        operation.Description ??= description;
    }
}
