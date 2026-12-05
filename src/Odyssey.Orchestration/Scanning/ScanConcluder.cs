using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Works out what a scan says about the versions the store holds, and writes the restatements.</summary>
public sealed class ScanConcluder(IScanStore store, Ecosystems ecosystems, ILogger<ScanConcluder> logger)
{
    /// <summary>
    /// Works out what the registry now says about the versions the store holds: restated metadata,
    /// removed versions, better notes, and each version's standing.
    /// </summary>
    internal async Task<ScanConclusions> ConcludeAsync(
        ScanTarget target,
        ScanPlan plan,
        ScanResult scanned,
        CancellationToken ct)
    {
        var versionComparer = ecosystems.VersionComparer(target.Ecosystem);
        var scanResult = InHeldSpelling(scanned, plan.Request.HeldVersions, versionComparer);

        var candidateBags = ParseCandidateBags(scanResult.RestatementCandidates);

        var (restatements, unheld) = await BuildRestatementsAsync(
            target.Id, scanResult.RestatementCandidates, candidateBags, versionComparer, ct);

        var (removals, absent) = await BuildRemovalsAsync(
            target, scanResult, plan.Request.HeldVersions, versionComparer, ct);

        var (notesToFill, recovered, upgraded) =
            FindNotesToFill(target.Id, plan.AwaitingNotes, scanResult.RecoveredEnrichments);

        return new ScanConclusions(
            NotesRetry.FoldInto([.. restatements, .. removals], notesToFill),
            RegistryStandings.Build(scanResult, candidateBags, absent),
            unheld,
            recovered,
            upgraded);
    }

    /// <summary>
    /// The scan with each restatement candidate we hold under another spelling renamed to ours, such as a
    /// registry's NuGet <c>1.0.0-beta</c> for a held <c>1.0.0-Beta</c>. Rows and reports go by our spelling.
    /// </summary>
    private static ScanResult InHeldSpelling(
        ScanResult scanResult, IReadOnlyList<string> heldVersions, StringComparer versionComparer)
    {
        var held = new HashSet<string>(heldVersions, versionComparer);

        return scanResult with
        {
            RestatementCandidates =
            [
                .. scanResult.RestatementCandidates.Select(candidate =>
                    held.TryGetValue(candidate.Version, out var ours) ? candidate with { Version = ours } : candidate),
            ],
        };
    }

    /// <summary>Applies the restatements, treating any failure as this scan's alone to lose.</summary>
    /// <remarks>
    /// Caught here so no store has to. No report depends on a restatement, the rows it follows have
    /// already committed, and the next scan restates again.
    /// </remarks>
    internal async Task RestateAsync(
        Guid integrationId, IReadOnlyList<VersionRestatement> restatements, CancellationToken ct)
    {
        if (restatements.Count == 0)
            return;

        try
        {
            await store.ApplyRestatementsAsync(integrationId, restatements, ct);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(ct))
        {
            logger.LogWarning(
                ex,
                "Restating {Count} version(s) of integration {IntegrationId} failed; " +
                "the next scan tries again.",
                restatements.Count, integrationId);
        }
    }

    /// <summary>Each restatement candidate's bag, parsed once, keyed by version; last wins on a repeat.</summary>
    private IReadOnlyDictionary<string, JsonObject?> ParseCandidateBags(IReadOnlyList<VersionInfo> candidates)
    {
        var bags = new Dictionary<string, JsonObject?>(candidates.Count, StringComparer.Ordinal);

        foreach (var candidate in candidates)
            bags[candidate.Version] = MetadataBag.TryParse(candidate.Metadata, logger);

        return bags;
    }

    /// <summary>
    /// The restatements for the candidates we hold whose merged bag would differ from what is stored, and the
    /// candidates no row holds in any spelling the ecosystem counts as the same, for the catch-up.
    /// </summary>
    /// <remarks>The store merges again at write time; this merge only filters, so a scan that changes nothing costs
    /// one cheap read and no writes. It can include too much, never too little.</remarks>
    private async Task<(IReadOnlyList<VersionRestatement> Restatements, IReadOnlyList<VersionInfo> Unheld)>
        BuildRestatementsAsync(
            Guid integrationId,
            IReadOnlyList<VersionInfo> candidates,
            IReadOnlyDictionary<string, JsonObject?> candidateBags,
            StringComparer versionComparer,
            CancellationToken ct)
    {
        if (candidates.Count == 0)
            return ([], []);

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.restatements.build");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("restatement.candidate.count", candidates.Count);

        List<VersionRestatement> restatements = [];
        var held = new HashSet<string>(versionComparer);
        var dropped = 0;

        await foreach (var (batch, stored) in store.StoredInBatchesAsync(
            integrationId, [.. candidates.Select(c => c.Version)], ct))
        {
            held.UnionWith(stored.Keys);
            var (found, droppedInBatch) = RestatementsIn(batch, stored, candidateBags);
            restatements.AddRange(found);
            dropped += droppedInBatch;
        }

        RecordRestated(activity, candidates: candidates.Count, changed: restatements.Count, dropped: dropped);

        return (restatements, [.. candidates.Where(c => !held.Contains(c.Version))]);
    }

    /// <summary>
    /// The batch's restatements, and how many candidates it dropped: no row holds them, or their bag did not parse.
    /// </summary>
    private static (List<VersionRestatement> Restatements, int Dropped) RestatementsIn(
        string[] batch,
        IReadOnlyDictionary<string, StoredVersionMetadata> stored,
        IReadOnlyDictionary<string, JsonObject?> candidateBags)
    {
        var restatements = new List<VersionRestatement>();
        var dropped = 0;

        foreach (var candidateVersion in batch)
        {
            var bag = candidateBags[candidateVersion];
            if (!stored.TryGetValue(candidateVersion, out var version) || bag is null)
            {
                dropped++;
                continue;
            }

            if (version.WouldChangeWith(bag))
                restatements.Add(new VersionRestatement(version.VersionId, bag));
        }

        return (restatements, dropped);
    }

    /// <summary>Tags the span and counts the candidates by result: changed, unchanged or dropped.</summary>
    private static void RecordRestated(Activity? activity, int candidates, int changed, int dropped)
    {
        activity?.SetTag("restatement.count", changed);
        activity?.SetTag("restatement.dropped.count", dropped);

        OdysseyMetrics.VersionsRestated.Add(changed, new KeyValuePair<string, object?>("result", "changed"));
        OdysseyMetrics.VersionsRestated.Add(
            candidates - changed - dropped, new KeyValuePair<string, object?>("result", "unchanged"));
        OdysseyMetrics.VersionsRestated.Add(dropped, new KeyValuePair<string, object?>("result", "dropped"));
    }

    /// <summary>
    /// The rows to restate to <c>removed</c>, and every held version this scan did not find, even one whose row
    /// already says so: a report is graded from what holds now, even when no row changes.
    /// </summary>
    /// <remarks>Nothing is concluded unless <see cref="ScanResult.CanConcludeAbsence"/>: absence from an incomplete
    /// list proves nothing, and a version wrongly called removed is a Critical report.</remarks>
    private async Task<(IReadOnlyList<VersionRestatement> Restatements, IReadOnlyList<string> Absent)>
        BuildRemovalsAsync(
            ScanTarget target,
            ScanResult scanResult,
            IReadOnlyList<string> held,
            StringComparer versionComparer,
            CancellationToken ct)
    {
        if (!scanResult.CanConcludeAbsence)
        {
            OdysseyMetrics.StandingDiffsSkipped.Add(
                1, new KeyValuePair<string, object?>("ecosystem", target.Ecosystem));
            return ([], []);
        }

        var observed = scanResult.ObservedVersions(versionComparer);
        var absent = held.Where(version => !observed.Contains(version)).ToList();
        if (absent.Count == 0)
            return ([], []);

        return (await DiffStandingAsync(target.Id, held.Count, absent, ct), absent);
    }

    /// <summary><see cref="MarkRemovedAsync"/> inside the standing-diff span, logging how many it marks.</summary>
    private async Task<List<VersionRestatement>> DiffStandingAsync(
        Guid integrationId, int heldCount, IReadOnlyList<string> absent, CancellationToken ct)
    {
        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.standing.diff");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("held.count", heldCount);
        activity?.SetTag("absent.count", absent.Count);

        var removals = await MarkRemovedAsync(integrationId, absent, ct);

        activity?.SetTag("removed.count", removals.Count);

        if (removals.Count > 0)
        {
            logger.LogInformation(
                "The registry no longer lists {Count} stored version(s) of integration {IntegrationId}; "
                + "marking them as removed.",
                removals.Count, integrationId);
        }

        return removals;
    }

    /// <summary>A restatement to <c>removed</c> for each absent version whose row does not already say so.</summary>
    private async Task<List<VersionRestatement>> MarkRemovedAsync(
        Guid integrationId, IReadOnlyList<string> absent, CancellationToken ct)
    {
        var removals = new List<VersionRestatement>();

        await foreach (var (batch, stored) in store.StoredInBatchesAsync(integrationId, absent, ct))
        {
            foreach (var version in batch)
            {
                var removed = RegistryStandingBag.Bag(RegistryStanding.Removed);

                if (stored.TryGetValue(version, out var row) && row.WouldChangeWith(removed))
                {
                    removals.Add(new VersionRestatement(row.VersionId, removed));
                }
            }
        }

        return removals;
    }

    /// <summary>
    /// The notes that beat what stored versions hold (see <see cref="NotesRetry.Find"/>), counted and
    /// logged by result.
    /// </summary>
    private (IReadOnlyDictionary<Guid, VersionEnrichment> NotesToFill, int Recovered, int Upgraded) FindNotesToFill(
        Guid integrationId,
        IReadOnlyDictionary<string, NotesAwaitingRetry> awaitingNotes,
        IReadOnlyDictionary<string, IReadOnlyList<VersionEnrichment>> recoveredEnrichments)
    {
        var (notesToFill, recovered, upgraded) = NotesRetry.Find(awaitingNotes, recoveredEnrichments);

        OdysseyMetrics.VersionNotesRetried.Add(
            recovered.Count, new KeyValuePair<string, object?>("result", "recovered"));
        OdysseyMetrics.VersionNotesRetried.Add(
            upgraded.Count, new KeyValuePair<string, object?>("result", "upgraded"));
        OdysseyMetrics.VersionNotesRetried.Add(
            awaitingNotes.Count - notesToFill.Count, new KeyValuePair<string, object?>("result", "missed"));

        if (recovered.Count > 0)
        {
            logger.LogInformation(
                "Found release notes for {Count} stored version(s) of integration {IntegrationId} that had none: {Versions}",
                recovered.Count, integrationId, string.Join(", ", recovered));
        }

        if (upgraded.Count > 0)
        {
            logger.LogInformation(
                "Replaced weak release notes for {Count} stored version(s) of integration {IntegrationId}: {Versions}",
                upgraded.Count, integrationId, string.Join(", ", upgraded));
        }

        return (notesToFill, recovered.Count, upgraded.Count);
    }
}
