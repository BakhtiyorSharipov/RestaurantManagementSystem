using FluentValidation;
using RestaurantManagementSystem.API.Responses;

namespace RestaurantManagementSystem.API.Middlewares;

public class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IWebHostEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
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

            logger.LogError(
                exception,
                "An unhandled exception occurred. TraceId: {TraceId}",
                context.TraceIdentifier);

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

            case UnauthorizedAccessException:
                statusCode = StatusCodes.Status403Forbidden;
                code = "FORBIDDEN";
                message = "You are not allowed to perform this action.";
                break;

            case KeyNotFoundException:
                statusCode = StatusCodes.Status404NotFound;
                code = "RESOURCE_NOT_FOUND";
                message = exception.Message;
                break;

            case InvalidOperationException:
                statusCode = StatusCodes.Status409Conflict;
                code = "INVALID_OPERATION";
                message = exception.Message;
                break;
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

        await context.Response.WriteAsJsonAsync(
            response,
            cancellationToken: context.RequestAborted);
    }
}