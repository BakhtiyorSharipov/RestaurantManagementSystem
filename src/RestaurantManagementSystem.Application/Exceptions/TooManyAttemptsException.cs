namespace RestaurantManagementSystem.Application.Exceptions;

/// <summary>Too many failed attempts; the caller should wait (HTTP 429).</summary>
public sealed class TooManyAttemptsException(TimeSpan retryAfter)
    : Exception("Too many failed login attempts.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
