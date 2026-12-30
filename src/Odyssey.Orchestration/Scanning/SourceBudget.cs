using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Which enrichment sources are still worth asking in one scan, and whether a failure gets a retry.</summary>
/// <remarks>One per scan, never shared between scans.</remarks>
/// <param name="clock">The clock a retry hint is judged against, the same one that made it.</param>
/// <param name="logger">The caller's logger, so the warnings keep the scanner's category.</param>
internal sealed class SourceBudget(TimeProvider clock, ILogger logger)
{
    /// <summary>
    /// How many versions a source may fail on before it is skipped for the rest of the scan. Two, so one
    /// bad response never costs the next version its notes, while a source that is down stops being asked.
    /// </summary>
    internal const int MaxFailedVersionsBeforeParking = 2;

    /// <summary>Sources parked for the rest of the scan, with the reason: told to come back later, or failing.</summary>
    private readonly ConcurrentDictionary<string, EnrichmentEnding> _parked = new();

    private readonly ConcurrentDictionary<string, byte> _retryAnnounced = new();

    private readonly ConcurrentDictionary<string, int> _failedVersions = new();

    private readonly ConcurrentDictionary<string, LoneStart> _starts = new();

    private readonly ConcurrentDictionary<string, SourceRecovery> _recoveries = new();

    /// <summary>The wait <paramref name="source"/> gets when it fails, and the turns of its retries.</summary>
    public SourceRecovery RecoveryOf(ConfiguredSource source) =>
        _recoveries.GetOrAdd(KeyFor(source), _ => new SourceRecovery(clock));

    /// <summary>The time on the clock that waits are judged against.</summary>
    public DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>Where the first requests to <paramref name="source"/> take turns.</summary>
    public LoneStart StartOf(ConfiguredSource source) => _starts.GetOrAdd(KeyFor(source), _ => new LoneStart());

    /// <summary>
    /// Whether <paramref name="source"/> is still worth asking. Asking a rate-limited endpoint again early
    /// is how a primary rate limit earns a secondary one.
    /// </summary>
    public bool MayAsk(ConfiguredSource source) => _parked.IsEmpty || !_parked.ContainsKey(KeyFor(source));

    /// <summary>Why <paramref name="source"/> is parked, or null when it is not.</summary>
    public EnrichmentEnding? ParkedReason(ConfiguredSource source) =>
        _parked.TryGetValue(KeyFor(source), out var reason) ? reason : null;

    /// <summary>
    /// Whether a request sent at <paramref name="askedAt"/> that failed gets its one retry, parking the source and reporting it when the answer is
    /// no. A source other versions parked meanwhile gets none.
    /// </summary>
    /// <remarks>Deciding and announcing are one call so the <c>TryAdd</c> dedupe stays atomic.</remarks>
    public bool TryClaimRetry(ConfiguredSource source, DateTimeOffset askedAt, TransientHttpRequestException failure)
    {
        if (!RecoveryOf(source).TryAllowRetry(askedAt, failure.RetryAfter))
        {
            if (TryPark(source, EnrichmentEnding.RateLimited))
            {
                logger.LogInformation(
                    "Enricher for {SourceType} at {SourceUrl} is unavailable until {RetryAfter:u} ({Reason}).",
                    source.Type.Word, source.SafeUrl, failure.RetryAfter, failure.Message);
                logger.LogWarning(
                    "{SourceType} at {Host} is rate-limited. This scan skips it for the rest of its versions. Later scans retry recent versions whose notes are missing or weak.",
                    source.Type.Word, HostOf(source));
            }

            return false;
        }

        if (!MayAsk(source))
            return false;

        if (_retryAnnounced.TryAdd(KeyFor(source), 0))
        {
            logger.LogInformation(
                "Enricher for {SourceType} at {SourceUrl} hit a temporary error; retrying once ({Reason}).",
                source.Type.Word, source.SafeUrl, failure.Message);
        }

        return true;
    }

    /// <summary>Records a failed version, parking the source at <see cref="MaxFailedVersionsBeforeParking"/>.</summary>
    /// <remarks>
    /// A failure no retry would change repeats on every version: an oversized release list downloads up
    /// to the cap again each time.
    /// </remarks>
    public void RecordFailure(ConfiguredSource source, Exception failure)
    {
        var failedVersions = _failedVersions.AddOrUpdate(KeyFor(source), 1, (_, count) => count + 1);

        if (failedVersions >= MaxFailedVersionsBeforeParking && TryPark(source, EnrichmentEnding.Failing))
        {
            logger.LogWarning(
                failure,
                "Enricher for {SourceType} at {SourceUrl} failed on {FailedVersions} versions. This scan skips it for the rest of its versions. Later scans retry recent versions whose notes are missing or weak.",
                source.Type.Word, source.SafeUrl, failedVersions);
        }
        else
        {
            logger.LogInformation(
                failure,
                "Enricher for {SourceType} at {SourceUrl} failed; this version keeps the notes it has.",
                source.Type.Word, source.SafeUrl);
        }
    }

    /// <summary>Whether this call parked the source, which also ends the wait for it.</summary>
    private bool TryPark(ConfiguredSource source, EnrichmentEnding reason)
    {
        if (!_parked.TryAdd(KeyFor(source), reason))
            return false;

        RecoveryOf(source).GiveUp();
        return true;
    }

    /// <summary>
    /// A rate limit is the host's, so its warning names the host, not the wait, and reads the same for every
    /// repository.
    /// </summary>
    private static string HostOf(ConfiguredSource source) =>
        Uri.TryCreate(source.Url, UriKind.Absolute, out var url) ? url.Host : source.SafeUrl;

    /// <summary>
    /// What counts as one source: type and URL, since one host reached as two source types is two budgets.
    /// The raw URL may carry a credential, so this key must never reach a log or a span.
    /// </summary>
    private static string KeyFor(ConfiguredSource source) => $"{source.Type.Word}|{source.Url}";
}
