namespace RestaurantManagementSystem.API.Responses;

public record ApiErrorResponse(
    int StatusCode,
    string Code,
    string Message,
    string TraceId,
    Dictionary<string, string[]>? Errors = null,
    string? Detail = null);