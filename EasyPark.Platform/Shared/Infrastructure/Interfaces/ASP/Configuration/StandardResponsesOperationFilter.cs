using EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Configuration;

/// <summary>
///     Completes every operation of the OpenAPI document (used by Scalar and Swagger UI) with the responses that
///     all endpoints share: 400 (validation), 401/403 for protected endpoints, 500, and the optional
///     <c>Accept-Language</c> header that selects the language of the error messages.
/// </summary>
public sealed class StandardResponsesOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        operation.Responses ??= new OpenApiResponses();
        operation.Parameters ??= new List<IOpenApiParameter>();

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "Accept-Language",
            In = ParameterLocation.Header,
            Required = false,
            Description = "Language of error messages: `en` (default) or `es`. The `lang` query parameter is also accepted.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Default = System.Text.Json.Nodes.JsonValue.Create(ApiLocalizer.English) }
        });

        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        var allowsAnonymous = metadata.OfType<IAllowAnonymous>().Any();
        var requiresAuthorization = !allowsAnonymous && metadata.OfType<IAuthorizeData>().Any();

        if (context.ApiDescription.HttpMethod is "POST" or "PUT")
            Add(operation, "400", "Invalid data (problem+json with `code`, e.g. `validation-error`).");
        if (requiresAuthorization)
        {
            Add(operation, "401", "Missing, invalid or expired Bearer token (`code`: `unauthenticated`).");
            Add(operation, "403", "The role or the resource owner does not allow the operation (`code`: `forbidden`).");
        }
        else
        {
            // Public endpoints do not need the JWT in the generated examples.
            operation.Security = new List<OpenApiSecurityRequirement>();
        }

        Add(operation, "500", "Unexpected error. The response includes a `traceId` to search the server logs.");
    }

    private static void Add(OpenApiOperation operation, string statusCode, string description)
    {
        operation.Responses!.TryAdd(statusCode, new OpenApiResponse { Description = description });
    }
}
