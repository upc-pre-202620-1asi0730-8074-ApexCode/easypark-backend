using EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Middleware;
using Microsoft.AspNetCore.Mvc;

namespace EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Localization;

/// <summary>
///     Response used when model binding fails (malformed JSON, wrong types, missing required members): an RFC 7807
///     validation problem with <c>code = validation-error</c>, translated to the requested language.
/// </summary>
public static class LocalizedValidationResponse
{
    public const string Code = "validation-error";

    public static IActionResult Create(ActionContext actionContext)
    {
        var httpContext = actionContext.HttpContext;
        var language = httpContext.GetLanguage();
        var errors = actionContext.ModelState
            .Where(entry => entry.Value is { Errors.Count: > 0 })
            .ToDictionary(
                entry => string.IsNullOrEmpty(entry.Key) ? "body" : entry.Key,
                entry => entry.Value!.Errors
                    .Select(error => ApiLocalizer.Translate(
                        string.IsNullOrWhiteSpace(error.ErrorMessage) ? "The value is not valid." : error.ErrorMessage,
                        language))
                    .ToArray());

        var problem = new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = ApiLocalizer.Title(StatusCodes.Status400BadRequest, language),
            Detail = ApiLocalizer.Translate("One or more validation errors occurred.", language),
            Instance = httpContext.Request.Path
        };
        problem.Extensions["code"] = Code;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;
        httpContext.Response.Headers.ContentLanguage = language;
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    }
}
