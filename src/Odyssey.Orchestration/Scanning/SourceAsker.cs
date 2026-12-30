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
        binding.Source.OutOfRange(versionString) is { } ending
            ? Task.FromResult(SourceAnswer.Ended(binding.Source, ending))
            : budget.StartOf(binding.Source).RunAsync(
                () => AskAsync(binding, versionString, releasedAt, cancellationToken), cancellationToken);

    /// <summary>
    /// Asks one enricher about one version, retrying once on a transient failure when the budget allows.
    /// </summary>
    private async Task<SourceAnswer> AskAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var source = binding.Source;
        var recovery = budget.RecoveryOf(source);
        await recovery.WaitForRetriesAsync(cancellationToken);

        if (!budget.MayAsk(source))
            return Parked(source);

        var attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
        if (attempt.Failure is not TransientHttpRequestException transient)
            return Settle(source, attempt);

        return budget.TryClaimRetry(source, attempt.AskedAt, transient)
            ? await recovery.RetryAsync(
                () => AskAgainAsync(binding, versionString, releasedAt, cancellationToken), cancellationToken)
            : Parked(source);
    }

    private async Task<SourceAnswer> AskAgainAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var source = binding.Source;

        if (!budget.MayAsk(source))
            return Parked(source);

        var attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
        return attempt.Failure is TransientHttpRequestException again && !budget.TryClaimRetry(source, attempt.AskedAt, again)
            ? Parked(source)
            : Settle(source, attempt);
    }

    /// <summary>Records what the source's last attempt came to, and answers with it.</summary>
    private SourceAnswer Settle(ConfiguredSource source, Attempt attempt)
    {
        if (attempt.Failure is not { } failure)
        {
            budget.RecoveryOf(source).RecordAnswer(attempt.AskedAt);
            Outcomes.Answered(source);
            return attempt.Enrichment is null
                ? SourceAnswer.Ended(source, EnrichmentEnding.ReturnedNothing)
                : SourceAnswer.WithNotes(source, attempt.Enrichment);
        }

        budget.RecordFailure(source, failure);
        Outcomes.Failed(source, failure);
        return SourceAnswer.Ended(source, EnrichmentEnding.Unreachable);
    }

    private SourceAnswer Parked(ConfiguredSource source) => SourceAnswer.Ended(source, budget.ParkedReason(source)!);

    /// <summary>One call to the enricher, with any failure returned instead of thrown.</summary>
    /// <remarks>
    /// Cancellation of the scan still throws: caught, it would record every version as having no notes.
    /// </remarks>
    private async Task<Attempt> TryEnrichAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var askedAt = budget.Now;
        try
        {
            return new Attempt(askedAt, await binding.Enricher.EnrichVersionAsync(
                binding.Descriptor, versionString, releasedAt, cancellationToken), null);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            return new Attempt(askedAt, null, ex);
        }
    }

    private readonly record struct Attempt(DateTimeOffset AskedAt, VersionEnrichment? Enrichment, Exception? Failure);
}
