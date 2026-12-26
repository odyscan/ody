using Microsoft.Extensions.Logging;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// A scan's sources: which ones the scanner is handed, and how each is charged with what happened to it.
/// The caller passes its own logger, so these lines log under the step that charged the source.
/// </summary>
internal static class ScanSources
{
    /// <summary>Charges each source whose credential the store could not resolve. Such a source is not scanned.</summary>
    public static void ChargeCredentialFailures(IEnumerable<ScanSourceState> sources, ILogger logger)
    {
        foreach (var source in sources.Where(s => !string.IsNullOrEmpty(s.CredentialError)))
        {
            logger.LogError("Cannot scan source {SourceId}: {Error}", source.Id, source.CredentialError);
            Fail(source, source.CredentialError, logger);
        }
    }

    /// <summary>What the scanner reads for each source it may scan: every source with no credential error.</summary>
    public static List<ConfiguredSource> Descriptors(ScanTarget target) =>
    [
        .. target.Sources
            .Where(source => string.IsNullOrEmpty(source.CredentialError))
            .Select(source => DescriptorFor(target, source)),
    ];

    /// <summary>
    /// Charges each source with what its own detector or enricher reported, and nothing else. A source with
    /// no outcome, never asked or already failed by its credential, is left as it is.
    /// </summary>
    public static void ChargeOutcomes(
        IEnumerable<ScanSourceState> sources, IReadOnlyDictionary<Guid, Exception?> outcomes, ILogger logger)
    {
        foreach (var source in sources)
        {
            if (!outcomes.TryGetValue(source.Id, out var failure))
                continue;

            if (failure is null)
                source.RecordSuccess(DateTime.UtcNow);
            else
                Fail(source, DescribeFailure(failure), logger);
        }
    }

    /// <summary>
    /// What a source's LastScanError may say. Everyone who can see the source reads it, and it is streamed
    /// live, so only a failure about how the source behaved is passed through. The full exception is in the
    /// logs.
    /// </summary>
    public static string DescribeFailure(Exception failure) =>
        DescribesSourceBehaviour(failure)
            ? $"Scan failed: {failure.Message}"
            : "Scan failed with an internal error. See the scan logs for details.";

    private static void Fail(ScanSourceState source, string error, ILogger logger)
    {
        if (source.RecordFailure(error, DateTime.UtcNow))
        {
            logger.LogWarning(
                "Source {SourceId} is now Unreachable after {FailureCount} failures in a row",
                source.Id,
                source.FailureCount);
        }
    }

    private static ConfiguredSource DescriptorFor(ScanTarget target, ScanSourceState source) =>
        new(
            source.Type,
            source.Url,
            PackageId: target.PackageId,
            SourceId: source.Id,
            Ecosystem: source.Ecosystem)
        {
            Credential = source.Credential,
            Baseline = source.Baseline,
            DetectorState = source.DetectorState,
            FirstVersion = source.FirstVersion,
            EndVersion = source.EndVersion,
        };

    private static bool DescribesSourceBehaviour(Exception failure) =>
        failure is HttpRequestException or TaskCanceledException or TimeoutException or InvalidDataException;
}
