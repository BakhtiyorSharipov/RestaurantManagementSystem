namespace RestaurantManagementSystem.Application.Exceptions;

/// <summary>The signed-in user may not perform this action (HTTP 403).</summary>
/// <remarks>Used instead of UnauthorizedAccessException, which .NET also throws for file permission errors.</remarks>
public sealed class ForbiddenException(string message) : Exception(message);
