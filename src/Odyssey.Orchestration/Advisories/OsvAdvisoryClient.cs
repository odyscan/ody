using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Orchestration.Advisories;

/// <inheritdoc />
public sealed partial class OsvAdvisoryClient(
    HttpClient httpClient,
    ILogger<OsvAdvisoryClient> logger,
    IAdvisoryDetailCache? detailCache = null)
    : IOsvAdvisoryClient
{
    /// <summary>OSV rejects a querybatch of more than 1000 queries.</summary>
    private const int MaxBatchSize = 1000;

    /// <summary>Caps parallel detail fetches, to stay polite to the public OSV API.</summary>
    private const int MaxHydrationConcurrency = 8;

    private const string CvssV4 = "CVSS_V4";
    private const string CvssV3 = "CVSS_V3";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdvisoryLookup>> QueryAsync(
        IReadOnlyList<OsvAdvisoryQuery> queries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(queries);

        if (queries.Count == 0)
        {
            return [];
        }

        using var activity = OrchestrationTelemetry.Source.StartActivity("osv.advisory.query", ActivityKind.Client);
        activity?.SetTag("osv.query.count", queries.Count);

        var perQuery = await CheckInChunksAsync(queries, cancellationToken).ConfigureAwait(false);
        var idsByQuery = ResolveBoundedIds(queries, perQuery);
        var advisoriesById = await HydrateDistinctAsync(idsByQuery, cancellationToken).ConfigureAwait(false);

        var results = new AdvisoryLookup[queries.Count];
        var checkedCount = 0;
        for (var i = 0; i < queries.Count; i++)
        {
            if (idsByQuery[i] is not { } ids)
            {
                results[i] = AdvisoryLookup.Unavailable;
                continue;
            }

            checkedCount++;
            results[i] = ids.Length == 0
                ? AdvisoryLookup.Clean
                : AdvisoryLookup.Found([.. ids.Select(id => advisoriesById[id])]);
        }

        activity?.SetTag("osv.checked.count", checkedCount);
        return results;
    }

    /// <summary>
    /// Each query's batch result, or <c>null</c> when it was not checked. A failed chunk, a short results
    /// array or a null element marks only those queries, so a bad answer is never read as clean.
    /// </summary>
    private async Task<OsvBatchResult?[]> CheckInChunksAsync(
        IReadOnlyList<OsvAdvisoryQuery> queries,
        CancellationToken cancellationToken)
    {
        var perQuery = new OsvBatchResult?[queries.Count];

        for (var offset = 0; offset < queries.Count; offset += MaxBatchSize)
        {
            var length = Math.Min(MaxBatchSize, queries.Count - offset);
            var batch = await QueryBatchAsync(queries, offset, length, cancellationToken).ConfigureAwait(false);
            for (var j = 0; j < length; j++)
            {
                perQuery[offset + j] = batch?.ElementAtOrDefault(j);
            }
        }

        return perQuery;
    }

    /// <summary>Each query's advisory ids, held to <see cref="AdvisoryBounds"/>; <c>null</c> means not checked.</summary>
    /// <remarks>
    /// The two bounds fail in opposite directions on purpose. A blank or too-long id cannot name a finding,
    /// so its query is not checked. Too many ids still means vulnerable, so the first N are kept.
    /// </remarks>
    private string[]?[] ResolveBoundedIds(IReadOnlyList<OsvAdvisoryQuery> queries, OsvBatchResult?[] perQuery)
    {
        var idsByQuery = new string[]?[queries.Count];

        var idBoundQueries = 0;
        var countCappedQueries = 0;

        for (var i = 0; i < queries.Count; i++)
        {
            if (perQuery[i] is not { } result)
            {
                continue;
            }

            idsByQuery[i] = [];
            if (result.Vulns is not { Length: > 0 })
            {
                continue;
            }

            var ids = result.Vulns
                .Select(v => v.Id)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (ids.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > AdvisoryBounds.MaxIdLength))
            {
                idBoundQueries++;
                CountBound("id", "not_checked");
                idsByQuery[i] = null;
                continue;
            }

            if (ids.Count > AdvisoryBounds.MaxAdvisoriesPerVersion)
            {
                countCappedQueries++;
                CountBound("advisory_count", "truncated");
            }

            idsByQuery[i] = [.. ids.Take(AdvisoryBounds.MaxAdvisoriesPerVersion)];
        }

        if (idBoundQueries > 0)
        {
            logger.LogWarning(
                "For {Affected} of {Total} package versions in this batch, OSV returned an advisory id that is empty or over {Max} characters. Reporting them as not vuln-checked.",
                idBoundQueries, queries.Count, AdvisoryBounds.MaxIdLength);
        }

        if (countCappedQueries > 0)
        {
            logger.LogWarning(
                "OSV returned more than {Max} advisories for {Affected} of {Total} package versions in this batch. Keeping that many for each; those versions still show as vulnerable.",
                AdvisoryBounds.MaxAdvisoriesPerVersion, countCappedQueries, queries.Count);
        }

        return idsByQuery;
    }

    /// <summary>
    /// The id escaped for a log line. It comes from the feed, and a raw CR/LF would forge lines in a text log.
    /// Ordinary GHSA and CVE ids pass through unchanged.
    /// </summary>
    private static string Loggable(string id) => Uri.EscapeDataString(id);

    private static void CountBound(string field, string outcome) =>
        OdysseyMetrics.RecordAdvisoryBound(field, outcome, "osv");

    /// <summary>
    /// Sends <paramref name="length"/> queries from <paramref name="offset"/> as one batch. Returns <c>null</c>
    /// when the call fails, so every query in it is reported not-checked instead of clean.
    /// </summary>
    private async Task<IReadOnlyList<OsvBatchResult?>?> QueryBatchAsync(
        IReadOnlyList<OsvAdvisoryQuery> queries,
        int offset,
        int length,
        CancellationToken cancellationToken)
    {
        var batchQueries = new OsvBatchQuery[length];
        for (var j = 0; j < length; j++)
        {
            var query = queries[offset + j];
            batchQueries[j] = new OsvBatchQuery(new OsvPackage(query.Identifier, query.OsvEcosystem), query.Version);
        }

        var request = new OsvBatchRequest(batchQueries);

        try
        {
            using var response = await httpClient
                .PostAsJsonAsync("v1/querybatch", request, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "OSV batch query for {Count} package(s) returned HTTP {Status}; reporting them all as not vuln-checked.",
                    length, (int)response.StatusCode);
                return null;
            }

            var payload = await response.Content
                .ReadFromJsonAsync<OsvBatchResponse>(JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            return payload?.Results ?? [];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("OSV batch query for {Count} package(s) timed out; reporting them all as not vuln-checked.", length);
            return null;
        }
        catch (Exception ex) when (IsRecoverableFetchFailure(ex))
        {
            logger.LogWarning(ex, "OSV batch query for {Count} package(s) failed; reporting them all as not vuln-checked.", length);
            return null;
        }
    }

    private sealed record OsvBatchRequest(
        [property: JsonPropertyName("queries")] OsvBatchQuery[] Queries);

    private sealed record OsvBatchQuery(
        [property: JsonPropertyName("package")] OsvPackage Package,
        [property: JsonPropertyName("version")] string Version);

    private sealed record OsvBatchResponse(
        [property: JsonPropertyName("results")] OsvBatchResult?[] Results);

    private sealed record OsvBatchResult(
        [property: JsonPropertyName("vulns")] OsvBatchVulnRef[]? Vulns);

    private sealed record OsvBatchVulnRef(
        [property: JsonPropertyName("id")] string Id);

    private sealed record OsvVulnerabilityDetail(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("summary")] string? Summary,
        [property: JsonPropertyName("severity")] OsvSeverity[]? Severity,
        [property: JsonPropertyName("database_specific")] OsvDatabaseSpecific? DatabaseSpecific,
        [property: JsonPropertyName("affected")] OsvAffected[]? Affected);

    private sealed record OsvDatabaseSpecific(
        [property: JsonPropertyName("severity")] string? Severity);

    private static bool IsRecoverableFetchFailure(Exception ex) =>
        ex is HttpRequestException or JsonException or NotSupportedException
            or InvalidOperationException or ResponseTooLargeException;
}
