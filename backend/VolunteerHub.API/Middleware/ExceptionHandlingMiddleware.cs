using FluentValidation;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.API.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            var mapping = MapException(exception);

            Log(context, exception, mapping);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = mapping.StatusCode;
            context.Response.ContentType = "application/json";

            await context.Response.WriteAsJsonAsync(
                new ErrorResponseDto(mapping.StatusCode, mapping.Title, mapping.Message));
        }
    }

    private void Log(HttpContext context, Exception exception, ErrorMapping mapping)
    {
        if (mapping.LogException)
        {
            logger.LogError(
                exception,
                "Unhandled exception while processing {Method} {Path}",
                context.Request.Method,
                context.Request.Path);
        }
        else
        {
            logger.LogWarning(
                exception,
                "Domain exception while processing {Method} {Path}: {Message}",
                context.Request.Method,
                context.Request.Path,
                mapping.Message);
        }
    }

    private static ErrorMapping MapException(Exception exception)
    {
        if (exception is ValidationException validationException)
        {
            var summaryMessage = string.Join(
                " | ",
                validationException.Errors.Select(e => e.ErrorMessage).Distinct());

            return new ErrorMapping(
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                string.IsNullOrWhiteSpace(summaryMessage) ? validationException.Message : summaryMessage,
                false);
        }

        if (exception is DomainException domain &&
            DomainException.IsSupportedStatusCode(domain.StatusCode))
        {
            return new ErrorMapping(domain.StatusCode, domain.Title, domain.Message, false);
        }

        return new ErrorMapping(
            StatusCodes.Status500InternalServerError,
            "Internal Server Error",
            "An unexpected error occurred.",
            true);
    }

    private sealed record ErrorMapping(
        int StatusCode,
        string Title,
        string Message,
        bool LogException);
}
