using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;

namespace Odyssey.Orchestration.Advisories;

public sealed partial class OsvAdvisoryClient
{
    /// <summary>Fetches each distinct id once, so an advisory shared by several packages costs one request.</summary>
    private async Task<ConcurrentDictionary<string, SecurityAdvisory>> HydrateDistinctAsync(
        string[]?[] idsByQuery,
        CancellationToken cancellationToken)
    {
        var distinctIds = idsByQuery
            .SelectMany(ids => ids ?? [])
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var advisoriesById = new ConcurrentDictionary<string, SecurityAdvisory>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(
            distinctIds,
            new ParallelOptions { MaxDegreeOfParallelism = MaxHydrationConcurrency, CancellationToken = cancellationToken },
            async (id, ct) => advisoriesById[id] = await HydrateOrFallbackAsync(id, ct).ConfigureAwait(false))
            .ConfigureAwait(false);
        return advisoriesById;
    }

    /// <summary>The finding without detail. The batch already proved the version affected, so the id stays.</summary>
    private static SecurityAdvisory FallbackAdvisory(string id) => new(
        id,
        Severity: string.Empty,
        CvssScore: null,
        Summary: string.Empty,
        FixedVersion: string.Empty,
        Url: OsvAdvisoryUrl.For(id));

    /// <remarks>
    /// <see cref="Parallel.ForEachAsync{TSource}(IEnumerable{TSource}, ParallelOptions, Func{TSource, CancellationToken, ValueTask})"/>
    /// cancels every sibling on the first unhandled exception, so one bad advisory would fail the whole query.
    /// </remarks>
    private async Task<SecurityAdvisory> HydrateOrFallbackAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            return await HydrateAsync(id, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogError(
                ex, "OSV detail lookup for {AdvisoryId} failed unexpectedly; keeping the finding without full detail.", Loggable(id));
            return FallbackAdvisory(id);
        }
    }

    /// <summary>
    /// Fetches detail for one id, or returns the fallback on any failure. The fallback is never cached, so
    /// the next run tries again.
    /// </summary>
    private async Task<SecurityAdvisory> HydrateAsync(string id, CancellationToken cancellationToken)
    {
        if (detailCache is not null && detailCache.TryGet(id, out var cached))
        {
            return cached;
        }

        var fallback = FallbackAdvisory(id);

        if (!id.TryToUrlPathSegment(out var idSegment))
        {
            logger.LogWarning(
                "Skipping the OSV detail lookup: {Reason}", UriPathSegmentExtensions.UnusableSegmentMessage(Loggable(id)));
            return fallback;
        }

        try
        {
            using var response = await httpClient
                .GetAsync($"v1/vulns/{idSegment}", cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "OSV detail lookup for {AdvisoryId} returned HTTP {Status}; keeping the finding without full detail.",
                    Loggable(id), (int)response.StatusCode);
                return fallback;
            }

            var detail = await response.Content
                .ReadFromJsonAsync<OsvVulnerabilityDetail>(JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            if (detail is null)
            {
                return fallback;
            }

            var advisory = ToAdvisory(id, detail);
            detailCache?.Set(id, advisory);
            return advisory;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("OSV detail lookup for {AdvisoryId} timed out; keeping the finding without full detail.", Loggable(id));
            return fallback;
        }
        catch (Exception ex) when (IsRecoverableFetchFailure(ex))
        {
            logger.LogWarning(ex, "OSV detail lookup for {AdvisoryId} failed; keeping the finding without full detail.", Loggable(id));
            return fallback;
        }
    }

    /// <summary>
    /// Maps a detail document to an advisory, holding each feed field to <see cref="AdvisoryBounds"/>.
    /// <paramref name="id"/> is the id that was requested, not <c>detail.Id</c>: it already passed the id bound, and
    /// the response could name a different id.
    /// </summary>
    private SecurityAdvisory ToAdvisory(string id, OsvVulnerabilityDetail detail)
    {
        var resolved = ResolveSeverity(detail.DatabaseSpecific, detail.Severity);
        var score = ScorableOrNull(ResolveScoreText(detail.Severity, resolved), id);

        return new SecurityAdvisory(
            Id: id,
            Severity: ClearedIfOver(
                CvssSeverity.NormalizeBand(resolved), AdvisoryBounds.MaxSeverityLength, "severity", id),
            CvssScore: score,
            Summary: TruncatedIfOver(
                detail.Summary ?? string.Empty, AdvisoryBounds.MaxSummaryLength, "summary", id),
            FixedVersion: ClearedIfOver(
                ResolveFixedVersion(detail.Affected), AdvisoryBounds.MaxFixedVersionLength, "fixed_version", id),
            Url: OsvAdvisoryUrl.For(id));
    }

    private string TruncatedIfOver(string value, int max, string field, string id)
    {
        if (value.Length <= max)
        {
            return value;
        }

        LogAndCountBound(field, "truncated", value.Length, max, id);
        return value.Truncated(max);
    }

    private string ClearedIfOver(string value, int max, string field, string id)
    {
        if (value.Length <= max)
        {
            return value;
        }

        LogAndCountBound(field, "cleared", value.Length, max, id);
        return string.Empty;
    }

    /// <summary>
    /// The CVSS score in <paramref name="resolved"/>, or <c>null</c> when there is none or it is outside the
    /// 0-10 range. The band is kept either way.
    /// </summary>
    private double? ScorableOrNull(string resolved, string id)
    {
        var (score, outOfRange) = CvssSeverity.ReadScore(resolved);
        if (outOfRange is double rejected)
        {
            logger.LogWarning(
                "OSV advisory {AdvisoryId} has a CVSS score of {Score}, outside 0-10. Dropping the score and keeping the severity band.",
                Loggable(id), rejected);
            CountBound("cvss_score", "cleared");
        }

        return score;
    }

    /// <remarks>
    /// Logged per advisory, unlike the id and count bounds: detail is fetched once per distinct id, so
    /// the volume stays small.
    /// </remarks>
    private void LogAndCountBound(string field, string outcome, int length, int max, string id)
    {
        logger.LogWarning(
            "OSV advisory {AdvisoryId} has a {Field} of {Length} characters, over the limit of {Max}; {Outcome}.",
            Loggable(id), field, length, max, outcome);
        CountBound(field, outcome);
    }

    /// <summary>The score text: the preferred numeric CVSS entry, else <paramref name="resolved"/>.</summary>
    /// <remarks>
    /// Kept apart from the band because a record can state both and they may disagree. The band stays as
    /// stated, since deriving it from the score could downgrade a stated CRITICAL.
    /// </remarks>
    private static string ResolveScoreText(OsvSeverity[]? severities, string resolved)
    {
        var numeric = severities?.Where(s => CvssSeverity.TryParseScore(s.Score, out _)).ToArray();
        var preferred = ResolveSeverity(null, numeric);
        return string.IsNullOrEmpty(preferred) ? resolved : preferred;
    }

    /// <summary>
    /// The severity to show: the source's text band (<c>database_specific.severity</c>) when present, else a
    /// CVSS entry (V4 over V3, then any other), so a plain CVE record does not show as "unknown".
    /// </summary>
    private static string ResolveSeverity(OsvDatabaseSpecific? databaseSpecific, OsvSeverity[]? severities)
    {
        if (!string.IsNullOrEmpty(databaseSpecific?.Severity))
        {
            return databaseSpecific.Severity;
        }

        var scored = severities?.Where(s => !string.IsNullOrEmpty(s.Score)).ToList();
        if (scored is not { Count: > 0 })
        {
            return string.Empty;
        }

        var preferred = scored.FirstOrDefault(s => string.Equals(s.Type, CvssV4, StringComparison.OrdinalIgnoreCase))
            ?? scored.FirstOrDefault(s => string.Equals(s.Type, CvssV3, StringComparison.OrdinalIgnoreCase))
            ?? scored[0];
        return preferred.Score ?? string.Empty;
    }

    /// <summary>
    /// The first fix across all affected ranges. For an advisory over several branches it may name another
    /// branch's fix; good enough for display, and the linked advisory has the full detail.
    /// </summary>
    private static string ResolveFixedVersion(OsvAffected[]? affected) =>
        affected?
            .SelectMany(a => a.Ranges ?? [])
            .SelectMany(r => r.Events ?? [])
            .Select(e => e.Fixed)
            .FirstOrDefault(f => !string.IsNullOrEmpty(f))
        ?? string.Empty;
}
