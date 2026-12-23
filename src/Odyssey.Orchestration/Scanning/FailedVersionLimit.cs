using Microsoft.Extensions.Logging;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Counts the versions a fallback changelog read failed for, so an outage stops costing a request per version.
/// A failure is logged and charged to no source.
/// </summary>
/// <remarks>One per reader. Versions are read one at a time, so the count needs no lock.</remarks>
internal sealed class FailedVersionLimit(string skipped, ILogger logger)
{
    private const int MaxFailedVersions = 2;

    private readonly HashSet<string> _failedVersions = new(StringComparer.Ordinal);

    public bool IsReached => _failedVersions.Count >= MaxFailedVersions;

    /// <summary>Whether <paramref name="version"/> may have notes nobody read: its read failed, or the limit is reached.</summary>
    public bool MayHaveMissed(string version) => IsReached || _failedVersions.Contains(version);

    /// <summary>Logs that <paramref name="file"/> could not be read for <paramref name="version"/>.</summary>
    public void Record(Exception exception, string file, string version)
    {
        _failedVersions.Add(version);
        if (IsReached)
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
