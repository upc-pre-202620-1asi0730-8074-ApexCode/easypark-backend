using System.Text.Json;
using EasyPark.Platform.Shared.Domain.Model.Exceptions;
using EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Middleware;

/// <summary>
///     Converts exceptions into RFC 7807 <c>application/problem+json</c> responses with an extra
///     <c>code</c> field. Title and detail are written in the language requested with <c>Accept-Language</c>
///     (en/es). Stack traces are never returned to the client.
/// </summary>
public class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainException exception)
        {
            logger.LogInformation("Business rule rejected {Method} {Path}: {Code}",
                context.Request.Method, context.Request.Path, exception.Code);
            await WriteProblemAsync(context, ToStatusCode(exception.Kind), exception.Code, exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogWarning("Concurrency conflict on {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status409Conflict, "concurrency-conflict",
                "The resource was modified by another operation. Reload the data and try again.");
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            logger.LogWarning("Unique constraint violation on {Method} {Path}", context.Request.Method,
                context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status409Conflict, "duplicate-value",
                "A record with the same unique value already exists.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug("Request {Path} was cancelled by the client", context.Request.Path);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unhandled error while processing {Method} {Path}", context.Request.Method,
                context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "internal-error",
                "The request could not be completed. Check the server logs using the traceId.");
        }
    }

    private static int ToStatusCode(DomainErrorKind kind)
    {
        return kind switch
        {
            DomainErrorKind.BadRequest => StatusCodes.Status400BadRequest,
            DomainErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            DomainErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            DomainErrorKind.NotFound => StatusCodes.Status404NotFound,
            DomainErrorKind.Conflict => StatusCodes.Status409Conflict,
            DomainErrorKind.Unprocessable => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status400BadRequest
        };
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase)
               || message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes a localized problem response (also used by authentication and model validation).</summary>
    public static async Task WriteProblemAsync(HttpContext context, int statusCode, string code, string detail)
    {
        if (context.Response.HasStarted) return;

        // Headers are not cleared on purpose: the CORS headers already added must be kept so that the
        // browser lets the Web Application read the error.
        var language = context.GetLanguage();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        context.Response.Headers.ContentLanguage = language;

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ApiLocalizer.Title(statusCode, language),
            Detail = ApiLocalizer.Translate(detail, language),
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem, SerializerOptions));
    }
}
