using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The update report from the version the workspace runs to the newest stable new version the registry offers,
/// graded before its body is generated, and the baseline row that may stand beside it.
/// </summary>
internal sealed record UpdateReportPlan
{
    private const string UnknownBaseline = "unknown";

    public required ReportInputs Inputs { get; init; }

    public required string FromVersion { get; init; }

    /// <summary>The scan's new versions up to the newest stable one the registry offers, lowest first.</summary>
    public required IReadOnlyList<VersionDelta> Deltas { get; init; }

    public required UpdateVerdict Update { get; init; }

    /// <summary>The advisories the update row this one replaces states, when the check could not run.</summary>
    public required IReadOnlyList<SecurityAdvisory> Carried { get; init; }

    /// <summary>The newest stable new version the registry offers, which the update moves to.</summary>
    public VersionDelta Newest => Deltas[^1];

    public string ToVersion => Newest.VersionString;

    /// <summary>Whether the baseline is a real version, so it may be stored.</summary>
    public bool HasBaseline => FromVersion != UnknownBaseline;

    /// <summary>The from-version an update off <paramref name="latestKnownVersion"/> is stored with.</summary>
    /// <param name="latestKnownVersion">The scan floor, or blank when no version was resolved.</param>
    public static string BaselineOf(string latestKnownVersion) =>
        string.IsNullOrWhiteSpace(latestKnownVersion) ? UnknownBaseline : latestKnownVersion;

    public static UpdateReportPlan For(ReportInputs inputs, string latestKnownVersion, IReadOnlyList<VersionDelta> deltas)
    {
        var fromVersion = BaselineOf(latestKnownVersion);

        var carried = inputs.AdvisoryUnavailable ? inputs.CarriedAdvisories(fromVersion) : [];
        var onlyNoticeKeepsAdvisory = inputs.AdvisoryUnavailable
            && carried.Count == 0
            && inputs.StatedCurrentVersionAdvisories(fromVersion).Count > 0;
        var update = FreezeSuppressionPolicy.GradeUpdate(
            onlyNoticeKeepsAdvisory ? FrozenState.None : inputs.Frozen,
            hasAdvisory: inputs.HasAdvisory, advisoryUnavailable: inputs.AdvisoryUnavailable,
            hasStatedAdvisory: carried.Count > 0);

        return new UpdateReportPlan
        {
            Inputs = inputs,
            FromVersion = fromVersion,
            Deltas = deltas,
            Update = update,
            Carried = carried,
        };
    }

    public ReportRequest Request(UpdateFacts facts, JsonObject? baselineMetadata)
    {
        var request = NotesRequest();
        return request with
        {
            BaselineMetadata = baselineMetadata,
            MayHaveMajorMigrationGuide = facts.MigrationGuides.MayNameAMajor,
            PublicApi = facts.PublicApi,
            HasUnreadPrereleaseNotes = facts.Prereleases.CouldNotLook,
            VersionChangelogs =
            [
                .. request.VersionChangelogs.Select(c => c with
                {
                    Prereleases = facts.Prereleases.ByStableVersion.GetValueOrDefault(c.VersionString, []),
                }),
            ],
        };
    }

    /// <summary>The request with the versions' own notes alone, before any fact is looked up.</summary>
    public ReportRequest NotesRequest() =>
        new(
            Inputs.Entry.Identifier,
            Inputs.Entry.Ecosystem,
            FromVersion,
            ToVersion,
            [.. Deltas.Select(Changelog)]);

    /// <summary>Every source's notes, best first, so the generator can pass over a stub.</summary>
    private static VersionChangelog Changelog(VersionDelta delta)
    {
        var notes = delta.Enrichments.RankedNotes();
        return new VersionChangelog(
            delta.VersionString, delta.ReleaseDate, [.. notes.Select(n => n.Text)], delta.Metadata)
        {
            WeakNotes = notes.Count(n => n.Kind.IsWeak),
            NotesUrl = notes.FirstOrDefault()?.Url ?? string.Empty,
        };
    }

    /// <summary>The versions as the report lists them, each with only the notes it keeps.</summary>
    public static IReadOnlyList<ChangeReportContent.IntermediateVersion> Listed(IReadOnlyList<VersionDelta> deltas) =>
        [.. deltas.Select(Reported)];

    private static ChangeReportContent.IntermediateVersion Reported(VersionDelta delta)
    {
        var kept = delta.Enrichments.StoredNotes();
        return new ChangeReportContent.IntermediateVersion(
            delta.VersionString, delta.ReleaseDate, kept is null ? [] : [kept.Text])
        {
            NoNotesReason = delta.NoNotesReason,
            NotesUrl = kept?.Url ?? string.Empty,
            NotesKind = kept?.Kind,
        };
    }

    /// <summary>The update row, with the advisories it states.</summary>
    /// <param name="generated">The report body the generator wrote.</param>
    /// <param name="facts">What was looked up beyond the notes.</param>
    public ChangeReportRecord Row(ChangeReportResult generated, UpdateFacts facts) =>
        new ChangeReportRecord
        {
            IntegrationId = Inputs.Entry.Id,
            Ecosystem = Inputs.Entry.Ecosystem,
            Identifier = Inputs.Entry.Identifier,
            FromVersion = FromVersion,
            ToVersion = ToVersion,
            GeneratedAt = DateTime.UtcNow,
            Content = Content(
                generated, ReportRows.Picked(Update.StatedAdvisories, Inputs.Advisories, Carried), facts),
        }.WithFreeze(Update.IsSuppressed, Inputs.AdvisoryUnavailable);

    public ChangeReportContent Content(
        ChangeReportResult generated, IReadOnlyList<SecurityAdvisory> stated, UpdateFacts facts) =>
        new ChangeReportContent(
            Newest.ReleaseDate,
            generated,
            Listed(Deltas),
            Inputs.ManifestPaths,
            stated)
        {
            MigrationGuides = facts.MigrationGuides.Guides,
            CompareUrl = facts.CompareLink.Url,
            PublicApiNotCompared = facts.PublicApi.NotCompared,
            UnreadNotesPages = UnreadNotesPages(),
            Homepage = CandidateLinks.Openable(Newest.Homepage),
        }.WithUnread(facts.Unread);

    /// <summary>Null when none is known because the registry failed to answer.</summary>
    private IReadOnlyList<string>? UnreadNotesPages()
    {
        var pages = CandidateLinks.NotesPages(
            Deltas.Reverse().Where(d => d.Enrichments.StoredNotes() is null).Select(d => d.UnreadNotesPage));
        return pages.Count == 0 && Deltas.Any(d => d.HasReadGap) ? null : pages;
    }

    /// <summary>
    /// Grades the baseline this update moves off, whose standing the update does not state. An advisory on the update
    /// already lifted the freeze, so the baseline row is neither hidden nor counted as lifted.
    /// </summary>
    /// <param name="concludedStanding">The standing this scan concluded on the baseline, or null.</param>
    /// <param name="deprecation">The registry's deprecation note on the baseline, or empty.</param>
    public CurrentVersionVerdict GradeBaseline(RegistryStanding? concludedStanding, string deprecation) =>
        FreezeSuppressionPolicy.GradeCurrentVersion(Inputs.FactsOn(FromVersion, concludedStanding, deprecation) with
        {
            FrozenState = Update.StatedAdvisories == StatedAdvisories.None ? Inputs.Frozen : FrozenState.None,
            AdvisoryAlreadyAccounted = true,
            UpdateCarriedStatedAdvisories = Inputs.StatedCurrentVersionAdvisories(FromVersion)
                .All(a => Carried.Any(c => string.Equals(c.Id, a.Id, StringComparison.Ordinal))),
        });

    /// <summary>The row on the baseline that <paramref name="verdict"/> asks for, or null.</summary>
    /// <param name="verdict">The baseline's verdict, from <see cref="GradeBaseline"/>.</param>
    public ChangeReportRecord? BaselineRow(CurrentVersionVerdict verdict) =>
        verdict.WritesRow
            ? ReportRows.CurrentVersion(
                Inputs,
                FromVersion,
                advisories: ReportRows.Picked(verdict.StatedAdvisories, Inputs.Advisories, Inputs.StatedCurrentVersionAdvisories(FromVersion)),
                verdict)
            : null;
}
