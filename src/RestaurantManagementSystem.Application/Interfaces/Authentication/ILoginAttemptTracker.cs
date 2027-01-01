namespace RestaurantManagementSystem.Application.Interfaces.Authentication;

/// <summary>
/// Counts failed logins per username. All tablets reach the API through the same Docker address,
/// so a per-device limit would lock out the whole restaurant; this locks only the guessed account.
/// </summary>
public interface ILoginAttemptTracker
{
    /// <summary>True while the account is locked; retryAfter says for how long.</summary>
    bool IsLockedOut(string username, out TimeSpan retryAfter);

    void RecordFailure(string username);

    void Reset(string username);
}
