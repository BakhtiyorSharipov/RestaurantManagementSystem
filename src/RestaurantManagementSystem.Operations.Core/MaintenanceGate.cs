using System.Security.Cryptography;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RestaurantManagementSystem.Manager.Tests")]

namespace RestaurantManagementSystem.Operations.Core;

public static class MaintenanceGate
{
    public static Task RunAsync(Restaurant restaurant, Func<CancellationToken, Task> operation, CancellationToken token = default) =>
        RunNamedAsync(restaurant.MutexName, operation, token);

    // Windows mutex ownership is thread-affine. Keep acquisition and release on one dedicated thread.
    internal static Task RunNamedAsync(string name, Func<CancellationToken, Task> operation, CancellationToken token = default) =>
        Task.Factory.StartNew(() =>
        {
            using var mutex = new Mutex(false, name);
            var owned = false;
            try
            {
                try { owned = mutex.WaitOne(0); }
                catch (AbandonedMutexException)
                {
                    owned = true;
                    throw new OperationFailure(Failure.Interrupted);
                }
                if (!owned) throw new OperationFailure(Failure.Busy);
                token.ThrowIfCancellationRequested();
                operation(token).GetAwaiter().GetResult();
            }
            finally
            {
                if (owned) mutex.ReleaseMutex();
            }
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
}

public enum Integrity { Verified, Missing, Redirected, Mismatch, Unreadable }

public static class Installation
{
    // The caller supplies a digest from a verified release. A local checksum alone never establishes trust.
    public static async Task<Integrity> CheckAsync(string file, string sha256, CancellationToken token = default)
    {
        if (!Path.IsPathFullyQualified(file) || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Expected an absolute path and SHA-256 digest.");
        token.ThrowIfCancellationRequested();
        try
        {
            var path = Path.GetFullPath(file);
            for (string? entry = path; entry != null; entry = Path.GetDirectoryName(entry))
                if (File.GetAttributes(entry).HasFlag(FileAttributes.ReparsePoint)) return Integrity.Redirected;
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            var hash = await SHA256.HashDataAsync(input, token);
            return hash.AsSpan().SequenceEqual(Convert.FromHexString(sha256)) ? Integrity.Verified : Integrity.Mismatch;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return Integrity.Missing; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Integrity.Unreadable; }
    }
}
