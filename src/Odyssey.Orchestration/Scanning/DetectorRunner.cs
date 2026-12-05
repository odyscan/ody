using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Runs a scan's version detectors in parallel. A failed detector is logged and becomes its source's
/// outcome; only cancellation throws. <paramref name="logger"/> is the scanner's, so warnings keep its category.
/// </summary>
internal sealed class DetectorRunner(VersionSourceFactory sourceFactory, Ecosystems ecosystems, ILogger logger)
{
    /// <summary>Asks each of <paramref name="detectorSources"/>, all with a resolved detector, for its versions.</summary>
    public async Task<DetectorRun> RunAsync(
        IReadOnlyList<ConfiguredSource> detectorSources,
        ScanRequest request,
        CancellationToken cancellationToken)
    {
        var context = request.ToScanContext();

        var detectorTasks = detectorSources.Select(source => DetectAsync(source, context, cancellationToken)).ToList();

        try
        {
            return Combine(await Task.WhenAll(detectorTasks));
        }
        catch when (cancellationToken.IsCancellationRequested)
        {
            logger.LogFaultsOnCancel(detectorTasks, "Version detector");
            throw;
        }
    }

    private async Task<SourceDetection> DetectAsync(
        ConfiguredSource source, ScanContext context, CancellationToken cancellationToken)
    {
        try
        {
            var detector = sourceFactory.GetDetector(source.Ecosystem)
                ?? throw new UnreachableException("Only a source whose detector resolved reaches the runner.");

            var detection = await detector.DetectVersionsAsync(
                source.ToDetectorDescriptor(), source.ScopeContext(context), cancellationToken);

            var listsWholeRegistry = detection.Enumerated
                && ecosystems.IsPublicFeed(source.Ecosystem, source.Url);
            return new SourceDetection(source, detection with { Enumerated = listsWholeRegistry }, Failure: null);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(
                ex,
                "Version detector failed for source {SourceType} at {SourceUrl}",
                source.Type.Word, source.SafeUrl);

            return new SourceDetection(source, VersionDetection.None, ex);
        }
    }

    private static DetectorRun Combine(SourceDetection[] results)
    {
        var everyDetectorEnumerated = results.Length > 0 && results.All(result => result.Detection.Enumerated);
        var detection = new VersionDetection(
            [.. results.SelectMany(result => result.Detection.Versions)],
            Enumerated: everyDetectorEnumerated);

        var outcomes = new Dictionary<Guid, Exception?>();
        var detectorStates = new Dictionary<Guid, string>();
        foreach (var result in results)
        {
            if (!result.Source.SourceId.HasValue)
                continue;

            var sourceId = result.Source.SourceId.Value;
            outcomes[sourceId] = result.Failure;
            if (result.Detection.DetectorState.Length > 0)
                detectorStates[sourceId] = result.Detection.DetectorState;
        }

        return new DetectorRun(detection, outcomes, detectorStates);
    }

    private sealed record SourceDetection(ConfiguredSource Source, VersionDetection Detection, Exception? Failure);
}
