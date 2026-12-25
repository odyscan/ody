using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Asks a scan's enrichment sources about its versions, within <paramref name="budget"/>.</summary>
/// <remarks>One per scan, for several versions at once.</remarks>
internal sealed class SourceAsker(IReadOnlyList<EnricherBinding> enrichers, SourceBudget budget, ILogger logger)
{
    /// <summary>What each source reported so far.</summary>
    public EnrichmentOutcomes Outcomes { get; } = new();

    /// <summary>Asks every enricher about one version, in parallel.</summary>
    /// <returns>One answer per enricher: its notes, or the ending that says why it gave none.</returns>
    public async Task<List<SourceAnswer>> AskEveryAsync(
        string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var enricherTaskList = enrichers
            .Select(binding => AskInTurnAsync(binding, versionString, releasedAt, cancellationToken))
            .ToList();

        try
        {
            return [.. await Task.WhenAll(enricherTaskList)];
        }
        catch when (cancellationToken.IsCancellationRequested)
        {
            logger.LogFaultsOnCancel(enricherTaskList, "Enricher");
            throw;
        }
    }

    private Task<SourceAnswer> AskInTurnAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken) =>
        binding.Source.AppliesTo(versionString)
            ? budget.StartOf(binding.Source).RunAsync(
                () => AskAsync(binding, versionString, releasedAt, cancellationToken), cancellationToken)
            : Task.FromResult(SourceAnswer.Ended(binding.Source, EnrichmentEnding.BeforeFirstVersion));

    /// <summary>
    /// Asks one enricher about one version, retrying once on a transient failure when the budget allows.
    /// </summary>
    private async Task<SourceAnswer> AskAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var source = binding.Source;

        if (!budget.MayAsk(source))
            return SourceAnswer.Ended(source, budget.ParkedReason(source)!);

        var attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
        var transient = attempt.Failure as TransientHttpRequestException;
        if (transient is not null)
        {
            if (!budget.TryClaimRetry(source, transient))
                return SourceAnswer.Ended(source, budget.ParkedReason(source)!);

            attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
            var again = attempt.Failure as TransientHttpRequestException;
            if (again is not null && !budget.TryClaimRetry(source, again))
                return SourceAnswer.Ended(source, budget.ParkedReason(source)!);
        }

        return Settle(source, attempt.Enrichment, attempt.Failure);
    }

    /// <summary>Records what the source's last attempt came to, and answers with it.</summary>
    private SourceAnswer Settle(ConfiguredSource source, VersionEnrichment? enrichment, Exception? failure)
    {
        if (failure is null)
        {
            Outcomes.Answered(source);
            return enrichment is null
                ? SourceAnswer.Ended(source, EnrichmentEnding.ReturnedNothing)
                : SourceAnswer.WithNotes(source, enrichment);
        }

        budget.RecordFailure(source, failure);
        Outcomes.Failed(source, failure);
        return SourceAnswer.Ended(source, EnrichmentEnding.Unreachable);
    }

    /// <summary>One call to the enricher, with any failure returned instead of thrown.</summary>
    /// <remarks>
    /// Cancellation of the scan still throws: caught, it would record every version as having no notes.
    /// </remarks>
    private static async Task<(VersionEnrichment? Enrichment, Exception? Failure)> TryEnrichAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        try
        {
            return (await binding.Enricher.EnrichVersionAsync(
                binding.Descriptor, versionString, releasedAt, cancellationToken), null);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            return (null, ex);
        }
    }
}
