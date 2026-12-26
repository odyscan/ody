using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.MigrationGuides;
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

    private const int MaxUnreadNotesPages = 3;

    public required ReportInputs Inputs { get; init; }

    public required string FromVersion { get; init; }

    /// <summary>The scan's new versions up to the newest stable one the registry offers, lowest first.</summary>
    public required IReadOnlyList<VersionDelta> Deltas { get; init; }

    public required UpdateVerdict Update { get; init; }

    /// <summary>The advisories the update row this one replaces states, when the check could not run.</summary>
    public required IReadOnlyList<SecurityAdvisory> Carried { get; init; }

    /// <summary>The maintainers' guides for the majors the update crosses.</summary>
    public MigrationGuideAnswer MigrationGuides { get; init; } = MigrationGuideAnswer.None;

    /// <summary>The GitHub page that compares the update's two versions.</summary>
    public CompareLink CompareLink { get; init; } = CompareLink.None;

    /// <summary>What the update removes from the package's public API.</summary>
    public PublicApiComparison PublicApi { get; init; } = PublicApiComparison.None;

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

    public ReportRequest Request(JsonObject? baselineMetadata) =>
        new(
            Inputs.Entry.Identifier,
            Inputs.Entry.Ecosystem,
            FromVersion,
            ToVersion,
            [.. Deltas.Select(Changelog)])
        {
            BaselineMetadata = baselineMetadata,
            MayHaveMajorMigrationGuide = MigrationGuides.MayNameAMajor,
            PublicApi = PublicApi,
        };

    /// <summary>Every source's notes, best first, so the generator can pass over a stub.</summary>
    private static VersionChangelog Changelog(VersionDelta delta)
    {
        var notes = delta.Enrichments.RankedNotes();
        return new VersionChangelog(
            delta.VersionString, delta.ReleaseDate, [.. notes.Select(n => n.Text)], delta.Metadata)
        {
            WeakNotes = notes.Count(n => n.Kind <= EnrichmentKind.RegistryMetadata),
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

    /// <summary>The update row, graded by the worse of the generated body and the advisories it states.</summary>
    /// <param name="generated">The report body the generator wrote.</param>
    /// <param name="hasUnreadNotes">Whether notes or guides may exist that this scan could not read.</param>
    public ChangeReportRecord Row(ChangeReportResult generated, bool hasUnreadNotes) =>
        new ChangeReportRecord
        {
            IntegrationId = Inputs.Entry.Id,
            Ecosystem = Inputs.Entry.Ecosystem,
            Identifier = Inputs.Entry.Identifier,
            FromVersion = FromVersion,
            ToVersion = ToVersion,
            GeneratedAt = DateTime.UtcNow,
            Content = Content(
                generated, ReportRows.Picked(Update.StatedAdvisories, Inputs.Advisories, Carried), hasUnreadNotes),
        }.WithFreeze(Update.IsSuppressed, Inputs.AdvisoryUnavailable);

    /// <summary>The report's content, graded by the worse of <paramref name="generated"/> and <paramref name="stated"/>.</summary>
    public ChangeReportContent Content(
        ChangeReportResult generated, IReadOnlyList<SecurityAdvisory> stated, bool hasUnreadNotes) =>
        new(
            Newest.ReleaseDate,
            generated with { Severity = generated.Severity.GradedBy(stated) },
            Listed(Deltas),
            Inputs.ManifestPaths,
            stated)
        {
            MigrationGuides = MigrationGuides.Guides,
            CompareUrl = CompareLink.Url,
            HasUnreadCompareLink = CompareLink.CouldNotLook,
            PublicApiNotCompared = PublicApi.NotCompared,
            HasReadPublicApi = !PublicApi.MayRetry,
            HasUnreadNotes = hasUnreadNotes,
            UnreadNotesPages = UnreadNotesPages(),
            Homepage = UnresolvedUpgrade.Openable(Newest.Homepage),
        };

    /// <summary>
    /// Newest first, since a package that gives each version its own page would fill the report with them. Null when
    /// none is known because the registry failed to answer.
    /// </summary>
    private string[]? UnreadNotesPages()
    {
        string[] pages =
        [
            .. Deltas.Reverse()
                .Where(d => d.Enrichments.StoredNotes() is null)
                .Select(d => UnresolvedUpgrade.Openable(d.UnreadNotesPage))
                .Where(page => page.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Take(MaxUnreadNotesPages),
        ];
        return pages.Length == 0 && Deltas.Any(d => d.HasReadGap) ? null : pages;
    }

    /// <summary>
    /// Grades the baseline this update moves off. An update report says nothing about where the registry
    /// stands, so a standing finding takes its own row beside it; on a scan with deltas only this reports it.
    /// </summary>
    /// <param name="concludedStanding">The standing this scan concluded on the baseline, or null.</param>
    /// <param name="deprecation">The registry's deprecation note on the baseline, or empty.</param>
    public CurrentVersionVerdict GradeBaseline(RegistryStanding? concludedStanding, string deprecation) =>
        FreezeSuppressionPolicy.GradeCurrentVersion(Inputs.FactsOn(FromVersion, concludedStanding, deprecation) with
        {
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
