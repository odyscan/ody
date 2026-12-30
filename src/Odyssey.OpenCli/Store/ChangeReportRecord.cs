using System.Text.RegularExpressions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// One <c>change_reports</c> row, keyed by <c>(ecosystem, identifier, from, to)</c>: the open report on an
/// integration's <c>from → to</c> move (<c>from == to</c> for its current version), or on a transitive
/// package. Written by <c>scan</c>, replaced by the next one, and rendered to Markdown on request.
/// </summary>
internal sealed partial record ChangeReportRecord
{
    /// <summary>Said in place of a command when <see cref="TypedPackage"/> is null.</summary>
    internal const string UnsafeToType = "the package name is not safe to paste into a shell";

    internal const string FreezeNoteUnavailable =
        "advisory check unavailable — not vuln-checked; held out of routine update reports";
    internal const string FreezeNoteNoAdvisory = "no security advisory — held out of routine update reports";

    /// <summary>The integration the report is about, or <c>null</c> for one on a version no integration covers.</summary>
    public required Guid? IntegrationId { get; init; }

    public required string Ecosystem { get; init; }

    public required string Identifier { get; init; }

    public required string FromVersion { get; init; }

    public required string ToVersion { get; init; }

    /// <summary><c>ecosystem:name</c>, as <c>report show</c> takes it.</summary>
    public string Package => $"{Ecosystem}:{Identifier}";

    /// <summary>
    /// <see cref="Package"/> for a command a reader copies, or null when <see cref="IsSafeToType"/> refuses the
    /// name. The bare name is checked, since <c>npm update --global</c> would read it as an option.
    /// </summary>
    public string? TypedPackage => IsSafeToType(Identifier) ? Package : null;

    /// <summary>The report's severity word (<c>Low</c> … <c>Critical</c>), advisories included, also stored as a column.</summary>
    public string Severity => Content.Severity.ToString();

    /// <summary>Held back because the integration is frozen and no advisory overrides the freeze.</summary>
    public bool IsSuppressed { get; init; }

    /// <summary>Why the report is suppressed; empty when it is not.</summary>
    public string FreezeNote { get; init; } = string.Empty;

    public required DateTime GeneratedAt { get; init; }

    public required ChangeReportContent Content { get; init; }

    /// <summary>The package's changelog and releases sources as the store has them now. Read with the row, never written.</summary>
    public IReadOnlyList<string> SourceUrls { get; init; } = [];

    public string Status => IsSuppressed ? "suppressed" : "active";

    /// <summary>
    /// A report on the current version itself, not on a move: an advisory affecting it, a registry standing
    /// that is no longer <c>offered</c>, or both.
    /// </summary>
    public bool IsCurrentVersionReport => string.Equals(FromVersion, ToVersion, StringComparison.Ordinal);

    /// <summary>Whether this is an update report that moves off <paramref name="version"/>.</summary>
    /// <param name="version">The version the workspace runs.</param>
    public bool IsUpdateFrom(string version) =>
        !IsCurrentVersionReport && string.Equals(FromVersion, version, StringComparison.Ordinal);

    /// <summary>The report has a security advisory, so it is a finding, not a routine update.</summary>
    public bool CarriesAdvisory => Content.SecurityAdvisories.Count > 0;

    /// <summary>
    /// A report on a version no integration covers: a transitive package, or another declared version of one.
    /// </summary>
    public bool IsOnUncoveredVersion => IntegrationId is null;

    /// <summary>A report on a version only the lock files name, so no manifest can be edited to change it.</summary>
    public bool IsTransitive => IsOnUncoveredVersion && TransitiveFix.AreAllLockFiles(Content.ManifestPaths ?? []);

    /// <summary>The report states a registry standing that is a finding in its own right.</summary>
    public bool CarriesStanding => RegistryStandingGrade.IsFinding(Content.Standing);

    /// <summary>The registry deprecated the report's version.</summary>
    public bool CarriesDeprecation => Content.Deprecation.Length > 0;

    /// <summary>
    /// The report has an advisory, a breaking change or a removed public name. A registry standing is not counted: the
    /// scan table and the handoff treat a delisted version differently.
    /// </summary>
    public bool CarriesKnownProblem =>
        CarriesAdvisory
        || Content.Report.Metadata.BreakingChanges.Length > 0
        || Content.Report.Metadata.RemovedApis.Length > 0;

    /// <summary>
    /// A report on <paramref name="version"/> itself: no release date, no versions in between, no changelog
    /// findings. A caller with a freeze sets suppression and its note with <c>with</c>.
    /// </summary>
    public static ChangeReportRecord OnCurrentVersion(
        Guid? integrationId, string ecosystem, string identifier, string version, CurrentVersionContent content) =>
        new()
        {
            IntegrationId = integrationId,
            Ecosystem = ecosystem,
            Identifier = identifier,
            FromVersion = version,
            ToVersion = version,
            GeneratedAt = DateTime.UtcNow,
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(content.Summary, content.Severity, new ChangeReportMetadata([], [], [], [])),
                IntermediateVersions: [],
                content.Paths,
                content.Advisories)
            {
                Standing = content.Standing,
                Deprecation = content.Deprecation,
            },
        };

    /// <summary>The same row, suppressed or not, with the freeze note that says why.</summary>
    /// <param name="suppressed">Whether the freeze holds the row back.</param>
    /// <param name="advisoryUnavailable">Whether the advisory check could not run, which the note then says.</param>
    public ChangeReportRecord WithFreeze(bool suppressed, bool advisoryUnavailable) =>
        this with
        {
            IsSuppressed = suppressed,
            FreezeNote = suppressed
                ? advisoryUnavailable ? FreezeNoteUnavailable : FreezeNoteNoAdvisory
                : string.Empty,
        };

    /// <summary>
    /// The row with its "not vuln-checked" note re-stamped after a clean check, or null when it has none.
    /// </summary>
    public ChangeReportRecord? RestampedAfterCleanCheck() =>
        FreezeNote == FreezeNoteUnavailable ? WithFreeze(IsSuppressed, advisoryUnavailable: false) : null;

    /// <summary>
    /// This update row stating exactly <paramref name="found"/>, generated now, or null when it already does.
    /// </summary>
    /// <param name="found">The advisories a check that worked found on the version the update moves off.</param>
    public ChangeReportRecord? Stating(IReadOnlyList<SecurityAdvisory> found) =>
        Content.SecurityAdvisories.ToHashSet().SetEquals(found)
            ? null
            : this with { GeneratedAt = DateTime.UtcNow, Content = Content with { SecurityAdvisories = found } };

    /// <summary>
    /// This update row re-graded for the freeze now, or null when its suppression stands. An advisory reveals it.
    /// </summary>
    /// <param name="frozenState">The integration's freeze now.</param>
    /// <param name="noticeHasAdvisory">Whether this run's current-version notice states an advisory.</param>
    /// <param name="advisoryUnavailable">Whether this run's advisory check could not run, for the freeze note.</param>
    public ChangeReportRecord? RegradedFor(FrozenState frozenState, bool noticeHasAdvisory, bool advisoryUnavailable)
    {
        var update = FreezeSuppressionPolicy.GradeUpdate(
            frozenState, hasAdvisory: CarriesAdvisory || noticeHasAdvisory, advisoryUnavailable: false);
        return update.IsSuppressed == IsSuppressed ? null : WithFreeze(update.IsSuppressed, advisoryUnavailable);
    }

    /// <summary>
    /// Whether this run contradicted every standing and deprecation finding this current-version row stands on.
    /// A row that also carries an advisory is left alone. <paramref name="concludedStanding"/> is the standing this
    /// scan concluded on the row's version, or null; <paramref name="gradedVersion"/> is the version the workspace
    /// runs.
    /// </summary>
    public bool IsFindingClearedBy(RegistryStanding? concludedStanding, string gradedVersion, CurrentVersionVerdict verdict) =>
        (CarriesStanding || CarriesDeprecation)
        && !CarriesAdvisory
        && IsStandingClearedBy(concludedStanding)
        && IsDeprecationClearedBy(gradedVersion, verdict);

    /// <summary>
    /// Whether the row states no standing finding this run still finds. A clean advisory check says nothing about
    /// the standing: only a concluded <c>offered</c> clears it.
    /// </summary>
    /// <param name="concludedStanding">The standing this scan concluded on the row's version, or null.</param>
    public bool IsStandingClearedBy(RegistryStanding? concludedStanding) =>
        !CarriesStanding || RegistryStandingGrade.FindingMayRetire(concludedStanding);

    /// <summary>
    /// Whether the row states no deprecation this run still finds. Only <paramref name="gradedVersion"/>'s
    /// deprecation was read, so a row on any other version keeps its own.
    /// </summary>
    /// <param name="gradedVersion">The version the workspace runs.</param>
    /// <param name="verdict">The verdict on <paramref name="gradedVersion"/>.</param>
    public bool IsDeprecationClearedBy(string gradedVersion, CurrentVersionVerdict verdict) =>
        !CarriesDeprecation || (string.Equals(FromVersion, gradedVersion, StringComparison.Ordinal) && !verdict.HasDeprecation);

    public bool HasSameKey(ChangeReportRecord other) =>
        string.Equals(Ecosystem, other.Ecosystem, StringComparison.Ordinal)
        && string.Equals(Identifier, other.Identifier, StringComparison.Ordinal)
        && string.Equals(FromVersion, other.FromVersion, StringComparison.Ordinal)
        && string.Equals(ToVersion, other.ToVersion, StringComparison.Ordinal);

    /// <summary>
    /// Whether a shell reads <paramref name="package"/> as one plain word. The name comes from the scanned
    /// repository, so any other name is never put in a command.
    /// </summary>
    public static bool IsSafeToType(string package) => SafeToType().IsMatch(package);

    [GeneratedRegex(@"^[A-Za-z0-9@][A-Za-z0-9@._/:+-]*\z")]
    private static partial Regex SafeToType();
}
