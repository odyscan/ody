namespace Odyssey.Orchestration.Scanning;

/// <summary>Thrown by an <see cref="IScanStore"/> when a scan's writes lost a race with a concurrent scan.</summary>
/// <remarks>
/// The scan fails, but its sources answered and are still healthy. Treated as a general failure, routine
/// contention would add up to a source marked unreachable.
/// </remarks>
public sealed class ScanStorageConflictException : Exception
{
    internal ScanStorageConflictException()
        : base("Another scan of the same integration saved first.")
    {
    }

    public ScanStorageConflictException(string message) : base(message)
    {
    }

    public ScanStorageConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
