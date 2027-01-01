using System.Threading.RateLimiting;
using RestaurantManagementSystem.API.Responses;

namespace RestaurantManagementSystem.API;

/// <summary>
/// Flood guard only. Behind Docker Desktop every tablet arrives from the same gateway address, so this
/// limit is shared by the whole restaurant; password guessing is stopped per account instead
/// (ILoginAttemptTracker).
/// </summary>
public static class LoginRateLimit
{
    public const string Policy = "login";
    public const int AttemptsPerMinute = 60;

    public static IServiceCollection AddLoginRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
                // The real client address; nginx forwards it and UseForwardedHeaders applies it.
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = AttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            options.OnRejected = async (rejected, cancellationToken) =>
            {
                var response = rejected.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

                await response.WriteAsJsonAsync(
                    new ApiErrorResponse(
                        StatusCodes.Status429TooManyRequests,
                        "TOO_MANY_ATTEMPTS",
                        "Too many login attempts. Wait a minute and try again.",
                        rejected.HttpContext.TraceIdentifier,
                        null,
                        null),
                    cancellationToken);
            };
        });
}
