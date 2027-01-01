namespace RestaurantManagementSystem.Application.Exceptions;

/// <summary>The caller is not signed in, or the credentials or session are no longer valid (HTTP 401).</summary>
public sealed class AuthenticationFailedException(string message) : Exception(message);
