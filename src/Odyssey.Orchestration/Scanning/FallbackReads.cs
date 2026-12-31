using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads fallback changelogs for a scan's versions. A temporary failure is retried once, after a wait all versions share.
/// The reads stop after <see cref="MaxFailedVersions"/>, or when the host asks for a longer wait than a scan gives. A
/// failure is logged and charged to no source.
/// </summary>
/// <remarks>One per reader. Several versions are read at once, so every use of the counts is locked.</remarks>
internal sealed class FallbackReads(string skipped, TimeProvider clock, ILogger logger)
{
    internal const int MaxFailedVersions = SourceBudget.MaxFailedVersionsBeforeParking;

    private readonly SourceRecovery _recovery = new(clock);
    private readonly HashSet<string> _failedVersions = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private bool _isToldToComeBackLater;
    private int _retries;

    public bool IsLimitReached
    {
        get { lock (_lock) return HasReachedTheLimit; }
    }

    private bool HasReachedTheLimit => _isToldToComeBackLater || _failedVersions.Count >= MaxFailedVersions;

    /// <summary>Whether <paramref name="version"/> may have notes nobody read: its read failed, or the limit is reached.</summary>
    public bool MayHaveMissed(string version)
    {
        lock (_lock)
            return HasReachedTheLimit || _failedVersions.Contains(version);
    }

    /// <summary>
    /// What <paramref name="read"/> finds in <paramref name="file"/> for <paramref name="version"/>, or null when it finds
    /// nothing, fails or is skipped. <see cref="MayHaveMissed"/> tells these apart.
    /// </summary>
    public async Task<VersionEnrichment?> ReadAsync(
        string file, string version, Func<Task<VersionEnrichment?>> read, CancellationToken cancellationToken)
    {
        await _recovery.WaitForRetriesAsync(cancellationToken);
        if (IsLimitReached)
            return null;

        var askedAt = clock.GetUtcNow();
        try
        {
            return await ReadOnceAsync(read, askedAt);
        }
        catch (TransientHttpRequestException ex) when (_recovery.TryAllowRetry(askedAt, ex.RetryAfter))
        {
            var level = Interlocked.Increment(ref _retries) == 1 ? LogLevel.Information : LogLevel.Debug;
            logger.Log(level, ex, "{File} could not be read for {Version}; retrying once.", file, version);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            Record(ex, file, version, isToldToComeBackLater: ex is TransientHttpRequestException);
            return null;
        }

        return await _recovery.RetryAsync(() => ReadAgainAsync(file, version, read, cancellationToken), cancellationToken);
    }

    /// <summary>Logs that <paramref name="file"/> could not be read for <paramref name="version"/>.</summary>
    public void Record(Exception exception, string file, string version) =>
        Record(exception, file, version, isToldToComeBackLater: false);

    private void Record(Exception exception, string file, string version, bool isToldToComeBackLater)
    {
        bool reachesTheLimit;
        lock (_lock)
        {
            var wasReached = HasReachedTheLimit;
            _failedVersions.Add(version);
            _isToldToComeBackLater |= isToldToComeBackLater;
            reachesTheLimit = !wasReached && HasReachedTheLimit;
        }

        if (reachesTheLimit)
        {
            _recovery.GiveUp();
            logger.LogWarning(exception,
                "{File} could not be read for {Version}; skipping {Skipped} for the rest of this scan.", file, version, skipped);
        }
        else
        {
            logger.LogWarning(exception, "{File} could not be read for {Version}.", file, version);
        }
    }

    /// <summary>Records a failure before its turn ends, so the next retry sees that the limit is reached.</summary>
    private async Task<VersionEnrichment?> ReadAgainAsync(
        string file, string version, Func<Task<VersionEnrichment?>> read, CancellationToken cancellationToken)
    {
        if (IsLimitReached)
            return null;

        var askedAt = clock.GetUtcNow();
        try
        {
            return await ReadOnceAsync(read, askedAt);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            var isToldToComeBackLater =
                ex is TransientHttpRequestException transient && !_recovery.TryAllowRetry(askedAt, transient.RetryAfter);
            Record(ex, file, version, isToldToComeBackLater);
            return null;
        }
    }

    private async Task<VersionEnrichment?> ReadOnceAsync(Func<Task<VersionEnrichment?>> read, DateTimeOffset askedAt)
    {
        var section = await read();
        _recovery.RecordAnswer(askedAt);
        return section;
    }
}
