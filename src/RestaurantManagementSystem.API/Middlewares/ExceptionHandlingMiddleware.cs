using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RestaurantManagementSystem.API.Responses;
using RestaurantManagementSystem.Application.Exceptions;

namespace RestaurantManagementSystem.API.Middlewares;

public class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IWebHostEnvironment environment)
{
    private static readonly System.Reflection.Assembly ApplicationAssembly =
        typeof(ForbiddenException).Assembly;

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The tablet went away (Wi-Fi dropped, page closed). Nobody is waiting for an answer,
            // and it is not a server fault, so it must not show up as an error alert in Manager.
            logger.LogInformation(
                "Request aborted by the client. TraceId: {TraceId}",
                context.TraceIdentifier);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = 499;
            }
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted)
            {
                logger.LogError(
                    exception,
                    "An exception occurred after the response started.");

                throw;
            }

            await HandleExceptionAsync(context, exception);
        }
    }

    private async Task HandleExceptionAsync(
        HttpContext context,
        Exception exception)
    {
        var statusCode = StatusCodes.Status500InternalServerError;
        var code = "INTERNAL_SERVER_ERROR";
        var message = "An unexpected error occurred.";
        Dictionary<string, string[]>? errors = null;
        string? retryAfter = null;

        switch (exception)
        {
            case ValidationException validationException:
                statusCode = StatusCodes.Status400BadRequest;
                code = "VALIDATION_ERROR";
                message = "One or more validation errors occurred.";

                errors = validationException.Errors
                    .GroupBy(x => x.PropertyName)
                    .ToDictionary(
                        group => group.Key,
                        group => group
                            .Select(x => x.ErrorMessage)
                            .Distinct()
                            .ToArray());

                break;

            case AuthenticationFailedException:
                statusCode = StatusCodes.Status401Unauthorized;
                code = "UNAUTHORIZED";
                message = exception.Message;
                break;

            case TooManyAttemptsException tooMany:
                statusCode = StatusCodes.Status429TooManyRequests;
                code = "TOO_MANY_ATTEMPTS";
                message = "Too many failed login attempts. Wait a few minutes and try again.";
                retryAfter = ((int)Math.Ceiling(tooMany.RetryAfter.TotalSeconds)).ToString();
                break;

            case ForbiddenException:
                statusCode = StatusCodes.Status403Forbidden;
                code = "FORBIDDEN";
                message = "You are not allowed to perform this action.";
                break;

            case KeyNotFoundException when FromApplication(exception):
                statusCode = StatusCodes.Status404NotFound;
                code = "RESOURCE_NOT_FOUND";
                message = exception.Message;
                break;

            case DbUpdateConcurrencyException:
                statusCode = StatusCodes.Status409Conflict;
                code = "CONCURRENCY_CONFLICT";
                message = "Someone else changed this record at the same time. Refresh and try again.";
                break;

            case DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }:
                statusCode = StatusCodes.Status409Conflict;
                code = "DUPLICATE";
                message = "A record with the same value already exists.";
                break;

            // Business rules throw InvalidOperationException from the Application layer. The same type
            // from EF or the framework is a bug, so its text must not reach the client.
            case InvalidOperationException when FromApplication(exception):
                statusCode = StatusCodes.Status409Conflict;
                code = "INVALID_OPERATION";
                message = exception.Message;
                break;
        }

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "An unhandled exception occurred. TraceId: {TraceId}",
                context.TraceIdentifier);
        }
        else
        {
            // Client errors (wrong password, validation, conflicts) are expected. Information level keeps
            // them out of Manager's alert list, which flags warn/fail lines, and skips the stack trace.
            logger.LogInformation(
                "Request failed with {StatusCode} {Code}: {Message}. TraceId: {TraceId}",
                statusCode,
                code,
                exception.Message,
                context.TraceIdentifier);
        }

        var response = new ApiErrorResponse(
            statusCode,
            code,
            message,
            context.TraceIdentifier,
            errors,
            environment.IsDevelopment()
                ? exception.ToString()
                : null);

        context.Response.Clear();
        context.Response.StatusCode = statusCode;

        if (retryAfter is not null)
        {
            context.Response.Headers.RetryAfter = retryAfter;
        }

        await context.Response.WriteAsJsonAsync(
            response,
            cancellationToken: context.RequestAborted);
    }

    // Async handlers throw from a compiler-generated state machine nested in the handler type,
    // which still belongs to the Application assembly.
    private static bool FromApplication(Exception exception) =>
        exception.TargetSite?.DeclaringType?.Assembly == ApplicationAssembly;
}
