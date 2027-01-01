using Microsoft.Extensions.Caching.Memory;
using RestaurantManagementSystem.Application.Interfaces.Authentication;

namespace RestaurantManagementSystem.Infrastructure.Authentication;

/// <summary>In-memory and per API process, which is enough for one restaurant server.</summary>
public sealed class LoginAttemptTracker(IMemoryCache cache) : ILoginAttemptTracker
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(2);

    private sealed class Entry
    {
        public int Failures;
        public DateTimeOffset? LockedUntil;
    }

    private readonly object _gate = new();

    private static string Key(string username) =>
        "login-failures:" + username.Trim().ToUpperInvariant();

    public bool IsLockedOut(string username, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;

        lock (_gate)
        {
            if (cache.TryGetValue(Key(username), out Entry? entry) &&
                entry?.LockedUntil is { } until &&
                until > DateTimeOffset.UtcNow)
            {
                retryAfter = until - DateTimeOffset.UtcNow;
                return true;
            }
        }

        return false;
    }

    public void RecordFailure(string username)
    {
        lock (_gate)
        {
            var key = Key(username);
            var entry = cache.Get<Entry>(key);

            // A finished lock starts a fresh count.
            if (entry is null || entry.LockedUntil <= DateTimeOffset.UtcNow)
            {
                entry = new Entry();
            }

            entry.Failures++;

            if (entry.Failures >= MaxFailures)
            {
                entry.LockedUntil = DateTimeOffset.UtcNow + LockDuration;
                cache.Set(key, entry, LockDuration);
                return;
            }

            cache.Set(key, entry, FailureWindow);
        }
    }

    public void Reset(string username)
    {
        lock (_gate)
        {
            cache.Remove(Key(username));
        }
    }
}
