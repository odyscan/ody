using Microsoft.Extensions.Logging;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Counts the versions a fallback changelog read failed for, so an outage stops costing a request per version.
/// A failure is logged and charged to no source.
/// </summary>
/// <remarks>One per reader. Several versions are read at once, so every use of the set is locked.</remarks>
internal sealed class FailedVersionLimit(string skipped, ILogger logger)
{
    internal const int MaxFailedVersions = SourceBudget.MaxFailedVersionsBeforeParking;

    private readonly HashSet<string> _failedVersions = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public bool IsReached
    {
        get { lock (_lock) return HasReachedTheLimit; }
    }

    private bool HasReachedTheLimit => _failedVersions.Count >= MaxFailedVersions;

    /// <summary>Whether <paramref name="version"/> may have notes nobody read: its read failed, or the limit is reached.</summary>
    public bool MayHaveMissed(string version)
    {
        lock (_lock)
            return HasReachedTheLimit || _failedVersions.Contains(version);
    }

    /// <summary>Logs that <paramref name="file"/> could not be read for <paramref name="version"/>.</summary>
    public void Record(Exception exception, string file, string version)
    {
        bool reachesTheLimit;
        lock (_lock)
            reachesTheLimit = _failedVersions.Add(version) && _failedVersions.Count == MaxFailedVersions;

        if (reachesTheLimit)
        {
            logger.LogWarning(exception,
                "{File} could not be read for {Version}; skipping {Skipped} for the rest of this scan.", file, version, skipped);
        }
        else
        {
            logger.LogWarning(exception, "{File} could not be read for {Version}.", file, version);
        }
    }
}
