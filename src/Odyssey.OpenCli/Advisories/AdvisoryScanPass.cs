using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Advisories;

namespace Odyssey.OpenCli.Advisories;

/// <summary>
/// Runs one batched OSV lookup at the start of a scan, over every integration's resolved version and every
/// transitive package, and stores the result per <c>(ecosystem, identifier, version)</c>. Only packages from a
/// public feed in an OSV-indexed ecosystem are sent: a private feed's package names must never reach OSV.
/// </summary>
internal sealed class AdvisoryScanPass(
    IOsvAdvisoryClient client,
    AdvisoryStore advisories,
    OsvAdvisoryGate gate,
    ILogger<AdvisoryScanPass> logger)
{
    /// <summary>
    /// Checks <paramref name="integrations"/> and <paramref name="transitive"/> against OSV and stores each
    /// completed result. Once OSV answers, the pass horizon moves, so a row this run could not refresh reads back
    /// as stale (not checked). Any other failure is logged and keeps the old results; only a cancel throws.
    /// </summary>
    public async Task RunAsync(
        IReadOnlyList<InventoryEntry> integrations,
        IReadOnlyList<TransitivePackageRecord> transitive,
        DateTime checkedAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrations);
        ArgumentNullException.ThrowIfNull(transitive);

        using var activity = OpenCliTelemetry.Source.StartActivity("advisory.scan.pass");

        var (eligible, queries) = EligiblePackages(integrations, transitive);

        if (queries.Count == 0)
        {
            return;
        }

        activity?.SetTag("eligible.count", eligible.Count);
        await CheckAndStoreAsync(eligible, queries, checkedAt, activity, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Queries OSV and stores the checked results; any failure but a cancel is logged.</summary>
    private async Task CheckAndStoreAsync(
        List<(string Ecosystem, string Identifier, string Version)> eligible,
        List<OsvAdvisoryQuery> queries,
        DateTime checkedAt,
        Activity? activity,
        CancellationToken cancellationToken)
    {
        try
        {
            var results = await client.QueryAsync(queries, cancellationToken).ConfigureAwait(false);
            var toPersist = CheckedSets(eligible, results);
            await advisories.UpsertSetsAsync(toPersist, checkedAt, cancellationToken).ConfigureAwait(false);
            activity?.SetTag("checked.count", toPersist.Count);
            logger.LogInformation(
                "Checked {Checked} of {Total} package version(s) against OSV.",
                toPersist.Count, queries.Count);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "OSV check of {Total} package version(s) failed; keeping the old advisory results this run.",
                queries.Count);
        }
    }

    /// <summary>Each eligible package and its OSV query, at the same index in both lists.</summary>
    private (List<(string Ecosystem, string Identifier, string Version)> Eligible, List<OsvAdvisoryQuery> Queries)
        EligiblePackages(IReadOnlyList<InventoryEntry> integrations, IReadOnlyList<TransitivePackageRecord> transitive)
    {
        var candidates = integrations
            .Select(e => (e.Ecosystem, e.Identifier, Version: e.ResolvedVersion, FeedUrl: e.ResolvedFeedUrl))
            .Concat(transitive.Select(p => (p.Ecosystem, p.Identifier, Version: (string?)p.Version, FeedUrl: p.SourceFeedUrl)));

        var eligible = new List<(string Ecosystem, string Identifier, string Version)>();
        var queries = new List<OsvAdvisoryQuery>();
        foreach (var (ecosystem, identifier, version, feedUrl) in candidates)
        {
            if (!gate.IsEligible(ecosystem, version, feedUrl))
            {
                continue;
            }

            eligible.Add((ecosystem, identifier, version!));
            queries.Add(new OsvAdvisoryQuery(gate.OsvName(ecosystem), identifier, version!));
        }

        return (eligible, queries);
    }

    private List<AdvisorySetRecord> CheckedSets(
        List<(string Ecosystem, string Identifier, string Version)> eligible, IReadOnlyList<AdvisoryLookup> results)
    {
        var toPersist = new List<AdvisorySetRecord>(eligible.Count);
        if (results.Count != eligible.Count)
        {
            logger.LogError(
                "OSV returned {ResultCount} results for {QueryCount} queries; saving no advisory results this run.",
                results.Count, eligible.Count);
            return toPersist;
        }

        for (var i = 0; i < eligible.Count; i++)
        {
            var lookup = results[i];
            if (!lookup.Checked)
            {
                continue;
            }

            var (ecosystem, identifier, version) = eligible[i];
            toPersist.Add(new AdvisorySetRecord(ecosystem, identifier, version, lookup.Advisories));
        }

        return toPersist;
    }
}
