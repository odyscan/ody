using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// One scan's enrichment: asks every enricher about each version, then about each stored version still
/// awaiting notes, all on one source budget.
/// </summary>
/// <remarks>One per scan, never shared: it holds the scan's budget, linked-changelog reader and outcomes.</remarks>
internal sealed class EnrichmentRun(
    IReadOnlyList<EnricherBinding> enrichers,
    SourceBudget budget,
    LinkedChangelogReader linkedChangelogs,
    PackageChangelogReader packageChangelogs,
    ILogger logger)
{
    private readonly EnrichmentOutcomes _outcomes = new();

    private readonly Dictionary<ConfiguredSource, HashSet<string>> _versionsParkingLeftWithoutNotes = [];

    /// <summary>
    /// A run over the sources that have an enricher, falling back to the changelogs the packages of
    /// <paramref name="detectorSources"/> ship, judging retry hints by <paramref name="clock"/>.
    /// </summary>
    public static EnrichmentRun For(
        VersionSourceFactory sourceFactory,
        IReadOnlyList<ConfiguredSource> enricherSources,
        IReadOnlyList<ConfiguredSource> detectorSources,
        TimeProvider clock,
        ILogger logger)
    {
        var changelogEnricher = sourceFactory.GetEnricher(ScanSourceType.Changelog);

        List<EnricherBinding> enrichers =
        [
            .. enricherSources
                .Select(source => (Source: source, Enricher: sourceFactory.GetEnricher(source.Type)))
                .Where(e => e.Enricher is not null)
                .Select(e => new EnricherBinding(e.Source, e.Source.ToEnricherDescriptor(), e.Enricher!)),
        ];

        return new EnrichmentRun(
            enrichers,
            new SourceBudget(clock, logger),
            new LinkedChangelogReader(changelogEnricher, OnlyPackageOf([.. enricherSources, .. detectorSources]), logger),
            new PackageChangelogReader(PackageLocators(sourceFactory, detectorSources), changelogEnricher, logger),
            logger);
    }

    /// <summary>The package the sources are for, or null when they are for several.</summary>
    private static string? OnlyPackageOf(IEnumerable<ConfiguredSource> sources) =>
        sources.Select(source => source.PackageId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var only] ? only : null;

    /// <summary>
    /// The locators for the packages of <paramref name="detectorSources"/> read without a credential. One read with a
    /// credential may be private, even on a public registry, so its name is never sent elsewhere.
    /// </summary>
    private static List<(SourceDescriptor, IPackageChangelogLocator)> PackageLocators(
        VersionSourceFactory sourceFactory, IReadOnlyList<ConfiguredSource> detectorSources)
    {
        var locators = new List<(SourceDescriptor, IPackageChangelogLocator)>();
        foreach (var source in detectorSources.Where(s => s.Credential.IsAnonymous))
        {
            if (sourceFactory.GetPackageChangelogLocator(source.Type) is { } locator)
                locators.Add((source.ToEnricherDescriptor(), locator));
        }

        return locators;
    }

    /// <summary>
    /// Asks every enricher about each of <paramref name="versionStrings"/> in budget order, then about each of
    /// <paramref name="awaitingNotes"/>: stored versions with their stored dates, asked last so new versions
    /// spend the budget first. <paramref name="versions"/> gives the detected release dates and metadata. A
    /// prerelease is not looked up unless <paramref name="tracksPrerelease"/>.
    /// </summary>
    public async Task<EnrichmentResult> EnrichAsync(
        IReadOnlyList<string> versionStrings,
        IReadOnlyDictionary<string, DateTime?> awaitingNotes,
        IReadOnlyDictionary<string, VersionInfo> versions,
        bool tracksPrerelease,
        CancellationToken cancellationToken)
    {
        var deltas = new List<VersionDelta>(versionStrings.Count);
        foreach (var versionString in versionStrings)
        {
            var version = versions.GetValueOrDefault(versionString);
            deltas.Add(VersionNormalizer.IsReported(versionString, tracksPrerelease)
                ? await EnrichVersionAsync(versionString, version, cancellationToken)
                : NotLookedUp(versionString, version));
        }

        var recovered = await RecoverAwaitingNotesAsync(awaitingNotes, versions, cancellationToken);

        return new EnrichmentResult(deltas, SummarizeParked(), recovered, _outcomes);
    }

    private async Task<VersionDelta> EnrichVersionAsync(
        string versionString, VersionInfo? version, CancellationToken cancellationToken)
    {
        var (answers, notes) = await AnswerAsync(versionString, version?.ReleasedAt, cancellationToken);

        if (notes.Count == 0)
            RecordUnanswered(answers, versionString);

        return new VersionDelta(
            versionString,
            version?.ReleasedAt ?? DateTime.MinValue,
            notes,
            ParseMetadata(versionString, version?.Metadata, logger))
        {
            NoNotesReason = notes.Count > 0 ? string.Empty : SourceAnswer.NoNotesReason(answers),
            HasUnansweredSource = answers.Any(a => a.WentUnanswered)
                || linkedChangelogs.MayHaveMissed(versionString)
                || packageChangelogs.MayHaveMissed(versionString),
        };
    }

    /// <summary>A version recorded with its metadata and no notes, and no reason, since no source was asked.</summary>
    private VersionDelta NotLookedUp(string versionString, VersionInfo? version) =>
        new(
            versionString,
            version?.ReleasedAt ?? DateTime.MinValue,
            [],
            ParseMetadata(versionString, version?.Metadata, logger));

    private void RecordUnanswered(IReadOnlyList<SourceAnswer> answers, string versionString)
    {
        foreach (var answer in answers.Where(a => a.WentUnanswered))
        {
            if (!_versionsParkingLeftWithoutNotes.TryGetValue(answer.Source, out var unanswered))
                _versionsParkingLeftWithoutNotes[answer.Source] = unanswered = [];
            unanswered.Add(versionString);
        }
    }

    /// <summary>
    /// The notes the enrichers now give stored versions that had none or weak ones. A miss is not counted
    /// against parking: the scan that stored the version already counted it.
    /// </summary>
    private async Task<Dictionary<string, IReadOnlyList<VersionEnrichment>>> RecoverAwaitingNotesAsync(
        IReadOnlyDictionary<string, DateTime?> awaitingNotes,
        IReadOnlyDictionary<string, VersionInfo> versions,
        CancellationToken cancellationToken)
    {
        var recovered = new Dictionary<string, IReadOnlyList<VersionEnrichment>>(StringComparer.Ordinal);
        foreach (var (versionString, storedReleasedAt) in awaitingNotes)
        {
            var releasedAt = versions.GetValueOrDefault(versionString)?.ReleasedAt ?? storedReleasedAt;
            var (_, notes) = await AnswerAsync(versionString, releasedAt, cancellationToken);
            if (notes.Count > 0)
                recovered[versionString] = notes;
        }

        return recovered;
    }

    /// <summary>
    /// One entry per source type and reason, so the summary counts integrations, not sources, and a version
    /// two sources of one type both missed counts once.
    /// </summary>
    private List<ParkedSource> SummarizeParked() =>
    [
        .. enrichers
            .Select(e => (e.Source, Reason: budget.ParkedReason(e.Source)))
            .Where(p => p.Reason is not null)
            .GroupBy(p => (p.Source.Type, Reason: p.Reason!))
            .Select(g => new ParkedSource(
                g.Key.Type,
                g.Key.Reason,
                g.SelectMany(p => _versionsParkingLeftWithoutNotes.GetValueOrDefault(p.Source) ?? []).Distinct().Count())),
    ];

    /// <summary>
    /// Asks every enricher about one version, then reads the changelog file their registry notes link to, then,
    /// with no changelog section yet, the changelog the package ships.
    /// </summary>
    /// <returns>What each enricher answered, and the notes the version ends up with.</returns>
    private async Task<(List<SourceAnswer> Answers, List<VersionEnrichment> Notes)> AnswerAsync(
        string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var answers = await AskEveryEnricherAsync(versionString, releasedAt, cancellationToken);
        var notes = await linkedChangelogs.AddToAsync(
            [.. answers.Select(a => a.Enrichment).OfType<VersionEnrichment>()], versionString, cancellationToken);
        notes = await packageChangelogs.AddToAsync(PackageNotes.Of(notes, versionString), versionString, cancellationToken);
        return (answers, notes);
    }

    /// <summary>Asks every enricher about one version, in parallel.</summary>
    /// <returns>One answer per enricher: its notes, or the ending that says why it gave none.</returns>
    private async Task<List<SourceAnswer>> AskEveryEnricherAsync(
        string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var enricherTaskList = enrichers
            .Select(binding => AskAsync(binding, versionString, releasedAt, cancellationToken))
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

    /// <summary>
    /// Asks one enricher about one version, retrying once on a transient failure when the budget allows.
    /// </summary>
    private async Task<SourceAnswer> AskAsync(
        EnricherBinding binding, string versionString, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var source = binding.Source;

        if (!source.AppliesTo(versionString))
            return SourceAnswer.Ended(source, EnrichmentEnding.BeforeFirstVersion);

        if (!budget.MayAsk(source))
            return SourceAnswer.Ended(source, budget.ParkedReason(source)!);

        var attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
        var transient = attempt.Failure as TransientHttpRequestException;
        if (transient is not null)
        {
            if (!budget.TryClaimRetry(source, transient))
                return SourceAnswer.Ended(source, EnrichmentEnding.RateLimited);

            attempt = await TryEnrichAsync(binding, versionString, releasedAt, cancellationToken);
            var again = attempt.Failure as TransientHttpRequestException;
            if (again is not null && !budget.TryClaimRetry(source, again))
                return SourceAnswer.Ended(source, EnrichmentEnding.RateLimited);
        }

        return Settle(source, attempt.Enrichment, attempt.Failure);
    }

    /// <summary>Records what the source's last attempt came to, and answers with it.</summary>
    private SourceAnswer Settle(ConfiguredSource source, VersionEnrichment? enrichment, Exception? failure)
    {
        if (failure is null)
        {
            _outcomes.Answered(source);
            return enrichment is null
                ? SourceAnswer.Ended(source, EnrichmentEnding.ReturnedNothing)
                : SourceAnswer.WithNotes(source, enrichment);
        }

        budget.RecordFailure(source, failure);
        _outcomes.Failed(source, failure);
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

    /// <summary>
    /// Parses a detector's metadata JSON. A string that is not a JSON object is logged and dropped, so one
    /// ecosystem's bad metadata cannot throw away the versions every other detector found.
    /// </summary>
    private static JsonObject? ParseMetadata(string version, string? metadata, ILogger logger)
    {
        if (metadata is null)
            return null;

        try
        {
            var parsed = JsonNode.Parse(metadata) as JsonObject;
            if (parsed is not null)
                return parsed;

            logger.LogWarning(
                "Version metadata for {Version} is valid JSON but not an object; ignoring it.", version);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Version metadata for {Version} is not valid JSON; ignoring it.", version);
        }

        return null;
    }
}
