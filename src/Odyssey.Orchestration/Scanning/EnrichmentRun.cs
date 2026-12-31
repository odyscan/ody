using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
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
    SavedAnswers saved,
    ILogger logger)
{
    /// <summary>How many versions are looked up at once.</summary>
    internal const int VersionsAtOnce = 8;

    /// <summary>
    /// The first versions are looked up one by one, as many as may fail before a source is parked, so a source that is
    /// down fails on the same versions in every scan. <see cref="LoneStart"/> covers a source that starts later.
    /// </summary>
    private const int VersionsReadAlone = SourceBudget.MaxFailedVersionsBeforeParking;

    private readonly SourceAsker _sources = new(enrichers, budget, logger);

    private readonly Dictionary<ConfiguredSource, HashSet<string>> _versionsParkingLeftWithoutNotes = [];

    /// <summary>
    /// A run over the sources that have an enricher, falling back to the changelogs the packages of
    /// <paramref name="detectorSources"/> ship, judging retry hints by <paramref name="clock"/>. It asks only about the
    /// versions <paramref name="saved"/> has no answer for.
    /// </summary>
    public static EnrichmentRun For(
        VersionSourceFactory sourceFactory,
        IReadOnlyList<ConfiguredSource> enricherSources,
        IReadOnlyList<ConfiguredSource> detectorSources,
        SavedAnswers saved,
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
            new LinkedChangelogReader(changelogEnricher, OnlyPackageOf([.. enricherSources, .. detectorSources]), clock, logger),
            new PackageChangelogReader(PackageLocators(sourceFactory, detectorSources), changelogEnricher, clock, logger),
            saved,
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
    /// Asks every enricher about each of <paramref name="versionStrings"/>, several at once, then about each of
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
        var answers = (await AnswerAsync(
                [.. versionStrings
                    .Where(v => VersionNormalizer.IsReported(v, tracksPrerelease))
                    .Distinct(StringComparer.Ordinal)
                    .Select(v => versions.GetValueOrDefault(v) ?? new VersionInfo(v, null))],
                cancellationToken))
            .ToDictionary(answer => answer.Version, StringComparer.Ordinal);
        foreach (var answer in answers.Values.Where(a => a.Notes.Count == 0))
            RecordUnanswered(answer);

        List<VersionDelta> deltas =
        [
            .. versionStrings.Select(v => answers.TryGetValue(v, out var answer)
                ? LookedUp(answer, versions.GetValueOrDefault(v))
                : NotLookedUp(v, versions.GetValueOrDefault(v))),
        ];
        var recovered = await RecoverAwaitingNotesAsync(awaitingNotes, versions, cancellationToken);

        return new EnrichmentResult(deltas, SummarizeParked(), recovered, _sources.Outcomes);
    }

    private VersionDelta LookedUp(VersionAnswer answer, VersionInfo? version) =>
        new(
            answer.Version,
            version?.ReleasedAt ?? DateTime.MinValue,
            answer.Notes,
            ParseMetadata(answer.Version, version?.Metadata, logger))
        {
            NoNotesReason = answer.NoNotesReason,
            HasUnansweredSource = answer.HasUnansweredSource,
            HasReadGap = answer.HasReadGap,
            UnreadNotesPage = answer.UnreadNotesPage,
            Homepage = version?.Homepage ?? string.Empty,
        };

    /// <summary>A version recorded with its metadata and no notes, and no reason, since no source was asked.</summary>
    private VersionDelta NotLookedUp(string versionString, VersionInfo? version) =>
        new(
            versionString,
            version?.ReleasedAt ?? DateTime.MinValue,
            [],
            ParseMetadata(versionString, version?.Metadata, logger));

    private void RecordUnanswered(VersionAnswer version)
    {
        foreach (var answer in version.Sources.Where(a => a.WentUnanswered))
        {
            if (!_versionsParkingLeftWithoutNotes.TryGetValue(answer.Source, out var unanswered))
                _versionsParkingLeftWithoutNotes[answer.Source] = unanswered = [];
            unanswered.Add(version.Version);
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
        var answers = await AnswerAsync(
            [.. awaitingNotes.Select(stored => versions.GetValueOrDefault(stored.Key) is { } listed
                ? listed with { ReleasedAt = listed.ReleasedAt ?? stored.Value }
                : new VersionInfo(stored.Key, stored.Value))],
            cancellationToken);
        return answers
            .Where(answer => answer.Notes.Count > 0)
            .ToDictionary(answer => answer.Version, IReadOnlyList<VersionEnrichment> (answer) => answer.Notes, StringComparer.Ordinal);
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

    /// <summary>The saved answers, and what <see cref="AskAsync"/> finds for the other versions, saved in turn.</summary>
    /// <returns>One answer per version, in no fixed order.</returns>
    private async Task<IReadOnlyList<VersionAnswer>> AnswerAsync(
        IReadOnlyList<VersionInfo> versions, CancellationToken cancellationToken)
    {
        List<VersionAnswer> reused = [];
        List<VersionInfo> toAsk = [];
        foreach (var version in versions)
        {
            if (saved.Find(version) is { } answer)
                reused.Add(VersionAnswer.From(answer));
            else
                toAsk.Add(version);
        }

        var asked = await AskAsync(toAsk, cancellationToken);
        await saved.SaveAsync([.. toAsk.Zip(asked)], cancellationToken);

        return [.. reused, .. asked];
    }

    /// <summary>
    /// Asks every enricher about each version and reads the changelog file their registry notes link to, then,
    /// for those with no changelog section yet, the changelog the package ships.
    /// </summary>
    /// <returns>One answer per version, in their order.</returns>
    private async Task<IReadOnlyList<VersionAnswer>> AskAsync(
        IReadOnlyList<VersionInfo> versions, CancellationToken cancellationToken)
    {
        var answers = new VersionAnswer[versions.Count];
        var alone = Math.Min(VersionsReadAlone, versions.Count);
        for (var index = 0; index < alone; index++)
            await AnswerOneAsync(index, cancellationToken);

        await Parallel.ForEachAsync(
            Enumerable.Range(alone, versions.Count - alone),
            new ParallelOptions { MaxDegreeOfParallelism = VersionsAtOnce, CancellationToken = cancellationToken },
            AnswerOneAsync);

        return await packageChangelogs.AddToAsync(answers, cancellationToken);

        async ValueTask AnswerOneAsync(int index, CancellationToken token) =>
            answers[index] = await AnswerFromSourcesAsync(versions[index].Version, versions[index].ReleasedAt, token);
    }

    private async Task<VersionAnswer> AnswerFromSourcesAsync(
        string version, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        var gaps = ReadGaps.Track();
        var sources = await _sources.AskEveryAsync(version, releasedAt, cancellationToken);
        var notes = await linkedChangelogs.AddToAsync(
            [.. sources.Select(a => a.Enrichment).OfType<VersionEnrichment>()], version, cancellationToken);
        return new VersionAnswer(version, sources, PackageNotes.Of(notes, version), linkedChangelogs.MayHaveMissed(version))
        {
            HasReadGap = gaps.Any,
            UnreadNotesPage = gaps.UnreadNotesPage,
        };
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
