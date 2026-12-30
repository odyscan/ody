using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Abstractions.Versioning;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Finds an integration's versions with its detectors, then enriches each new one with release notes.</summary>
/// <remarks>
/// Detectors run in parallel, then all enrichers for each version. A failed source is logged and recorded
/// in <see cref="ScanResult.SourceOutcomes"/>, and the scan goes on. Cancellation propagates.
/// </remarks>
internal sealed class IntegrationScannerService(
    VersionSourceFactory sourceFactory,
    ILogger<IntegrationScannerService> logger,
    TimeProvider timeProvider,
    IEnumerable<IDetectedVersionResolver> detectedVersionResolvers,
    Ecosystems ecosystems,
    ISavedAnswerStore savedAnswers) : IIntegrationScanner
{
    public async Task<ScanResult> ScanAsync(
        ScanRequest request,
        CancellationToken cancellationToken = default)
    {
        using var activity = StartScanSpan(request);

        try
        {
            var (detectorSources, enricherSources) = sourceFactory.SeparateSources(request.Sources);
            if (detectorSources.Count == 0)
                return NoDetector(request);

            var run = await DetectAsync(detectorSources, request, cancellationToken);
            var versions = SortDetected(run.Detection.Versions, request);
            ReportSorted(versions, request, activity);
            var enrichment = await EnrichAsync(versions, enricherSources, detectorSources, request, cancellationToken);

            OdysseyMetrics.DependenciesDiscovered.Add(enrichment.Deltas.Count,
                new TagList { { "ecosystem", request.Ecosystem } });

            return ToResult(run, versions, enrichment);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private static Activity? StartScanSpan(ScanRequest request)
    {
        var activity = OrchestrationTelemetry.Source.StartActivity(OrchestrationTelemetry.ScanSpanName);
        activity?.SetTag("integration.id", request.IntegrationId.ToString());
        activity?.SetTag("ecosystem", request.Ecosystem);
        activity?.SetTag("source.count", request.Sources.Count);
        return activity;
    }

    /// <summary>
    /// An empty result reads the same as a clean poll, so this warns, or a wiring mistake looks like
    /// "nothing changed".
    /// </summary>
    private ScanResult NoDetector(ScanRequest request)
    {
        logger.LogWarning(
            "Scan of integration {IntegrationId} found no version detector for ecosystem " +
            "'{Ecosystem}' among {SourceCount} source(s); reporting no new versions.",
            request.IntegrationId, request.Ecosystem, request.Sources.Count);
        return ScanResult.Empty;
    }

    private async Task<DetectorRun> DetectAsync(
        IReadOnlyList<ConfiguredSource> detectorSources, ScanRequest request, CancellationToken cancellationToken)
    {
        using var detectActivity = OrchestrationTelemetry.Source.StartActivity(OrchestrationTelemetry.DetectSpanName);
        detectActivity?.SetTag("detector.count", detectorSources.Count);
        var run = await new DetectorRunner(sourceFactory, ecosystems, logger)
            .RunAsync(detectorSources, request, cancellationToken);
        detectActivity?.SetTag("versions.enumerated", run.Detection.Enumerated);
        return run;
    }

    /// <summary>
    /// Runs the resolvers over the detected versions, so versions that must stay apart are renamed before
    /// duplicates merge, then sorts them for the request.
    /// </summary>
    private DetectedVersions SortDetected(IReadOnlyList<VersionInfo> detected, ScanRequest request)
    {
        var resolved = detectedVersionResolvers.Aggregate(detected, (current, resolver) => resolver.Resolve(current));
        return DetectedVersions.From(WithoutOverlong(resolved, request), request);
    }

    /// <summary>Leaves out the versions a store may have no room for, so one of them can't fail the whole scan.</summary>
    private IReadOnlyList<VersionInfo> WithoutOverlong(IReadOnlyList<VersionInfo> versions, ScanRequest request)
    {
        var kept = versions.Where(v => v.Version.Length <= VersionBounds.MaxVersionLength).ToList();
        if (kept.Count < versions.Count)
        {
            logger.LogWarning(
                "Skipped {Count} version(s) of integration {IntegrationId} that are longer than {MaxLength} characters.",
                versions.Count - kept.Count, request.IntegrationId, VersionBounds.MaxVersionLength);
        }

        return kept;
    }

    /// <summary>Tags the scan span with what the sort found, and logs the backports left for later scans.</summary>
    private void ReportSorted(DetectedVersions versions, ScanRequest request, Activity? activity)
    {
        if (request.UntilVersion is not null)
        {
            activity?.SetTag("until.version", request.UntilVersion);
            activity?.SetTag("until.dropped.count", versions.DroppedByUntil);
        }

        if (versions.DeferredBackports > 0)
        {
            logger.LogInformation(
                "Integration {IntegrationId} has {Count} backport(s) over this scan's limit of {Limit}; later scans record them.",
                request.IntegrationId, versions.DeferredBackports, KnownVersionSetExtensions.BackportLimit);
        }

        activity?.SetTag("restatement.candidate.count", versions.RestatementCandidates.Count);
        activity?.SetTag("backport.count", versions.Backports.Count);
    }

    private async Task<EnrichmentResult> EnrichAsync(
        DetectedVersions versions,
        IReadOnlyList<ConfiguredSource> enricherSources,
        IReadOnlyList<ConfiguredSource> detectorSources,
        ScanRequest request,
        CancellationToken cancellationToken)
    {
        using var enrichActivity = OrchestrationTelemetry.Source.StartActivity(OrchestrationTelemetry.EnrichSpanName);
        enrichActivity?.SetTag("version.count", versions.New.Count);
        enrichActivity?.SetTag("enricher.count", enricherSources.Count);
        enrichActivity?.SetTag("awaiting_notes.count", request.VersionsAwaitingNotes.Count);

        var saved = await SavedAnswers.LoadAsync(
            savedAnswers, request, timeProvider.GetUtcNow().UtcDateTime, logger, cancellationToken);
        return await EnrichmentRun.For(sourceFactory, enricherSources, detectorSources, saved, timeProvider, logger).EnrichAsync(
            versions.ToEnrich, request.VersionsAwaitingNotes, versions.Unique, request.TracksPrerelease, cancellationToken);
    }

    private static ScanResult ToResult(DetectorRun run, DetectedVersions versions, EnrichmentResult enrichment)
    {
        var (newDeltas, backportDeltas) = versions.SplitDeltas(enrichment.Deltas);
        return new ScanResult(
            newDeltas,
            versions.RestatementCandidates,
            run.Detection.Enumerated,
            enrichment.Outcomes.MergedWith(run.Outcomes))
        {
            Backports = backportDeltas,
            Parked = enrichment.Parked,
            RecoveredEnrichments = enrichment.Recovered,
            DetectorStates = run.DetectorStates,
        };
    }
}
