using System.Text.Json.Serialization;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// What a render needs beyond the report's identity, captured at scan time. Stored as JSON: a shape change here or
/// in its types bumps <see cref="LocalStoreSchema.CurrentSchemaVersion"/>, unless older rows still render the same.
/// <paramref name="ManifestPaths"/> are the files the reader edits: the manifests that declare the version, and on
/// a report with <see cref="ChangeReportRecord.IsOnUncoveredVersion"/> also the lock files that resolve it.
/// </summary>
internal sealed record ChangeReportContent(
    DateTime ReleasedAt,
    ChangeReportResult Report,
    IReadOnlyList<ChangeReportContent.IntermediateVersion> IntermediateVersions,
    IReadOnlyList<string> ManifestPaths,
    IReadOnlyList<SecurityAdvisory> SecurityAdvisories)
{
    /// <summary>Stored in place of a release date when none is known.</summary>
    internal static readonly DateTime NoReleaseDate = DateTime.MinValue;

    /// <summary>
    /// The report's grade: the worse of <see cref="Report"/>'s own and <see cref="SecurityAdvisories"/>. On an update,
    /// <see cref="Report"/>'s own leaves the advisories out; on a current-version or transitive report it counts them.
    /// </summary>
    [JsonIgnore]
    public Severity Severity => Report.Severity.GradedBy(SecurityAdvisories);

    /// <summary>
    /// Where the registry stood on this report's version when it was graded, or null. Stored as its word, an
    /// empty word for none, so retirement can tell a standing finding from a plain advisory notice.
    /// </summary>
    [JsonConverter(typeof(RegistryStandingWordConverter))]
    public RegistryStanding? Standing { get; init; }

    /// <summary>
    /// The registry's deprecation note on this report's version when it was graded, or empty. Stored so
    /// retirement can tell what the row stood on.
    /// </summary>
    public string Deprecation { get; init; } = string.Empty;

    /// <summary>The maintainers' guides for the majors this update crosses, lowest first; empty when it crosses none.</summary>
    public IReadOnlyList<MigrationGuide> MigrationGuides { get; init; } = [];

    /// <summary>The GitHub page that compares the update's two versions; empty when none is known.</summary>
    public string CompareUrl { get; init; } = string.Empty;

    /// <summary>Whether the lookup for <see cref="CompareUrl"/> failed or was not made, so a later scan tries it again.</summary>
    public bool HasUnreadCompareLink { get; init; }

    /// <summary>Why the public API of the update's two versions was not compared; empty when it was.</summary>
    public string PublicApiNotCompared { get; init; } = string.Empty;

    /// <summary>
    /// Whether the public API comparison is settled. False after a failed download, and on rows from before it, so a
    /// later scan compares it.
    /// </summary>
    public bool HasReadPublicApi { get; init; }

    /// <summary>
    /// Whether release notes or migration guides may exist that the scan could not read, as offline or when
    /// rate-limited. A later scan that can read them updates the report. False on rows from before it.
    /// </summary>
    public bool HasUnreadNotes { get; init; }

    /// <summary>
    /// The pages the registry names for the notes of versions left without any, newest first, a few at most. Null on
    /// rows from before it and when the registry failed to answer, so a later scan adds them.
    /// </summary>
    public IReadOnlyList<string>? UnreadNotesPages { get; init; }

    /// <summary>What a later scan tries again, from the marks above.</summary>
    [JsonIgnore]
    public UnreadFacts Unread =>
        (HasUnreadNotes ? UnreadFacts.NotesOrGuides : UnreadFacts.None)
        | (HasUnreadCompareLink ? UnreadFacts.CompareLink : UnreadFacts.None)
        | (HasReadPublicApi ? UnreadFacts.None : UnreadFacts.PublicApi)
        | (UnreadNotesPages is null ? UnreadFacts.NotesPages : UnreadFacts.None);

    /// <summary>
    /// The content with the marks for <paramref name="unread"/>. <see cref="UnreadFacts.NotesPages"/> has none to set:
    /// a null <see cref="UnreadNotesPages"/> says it.
    /// </summary>
    public ChangeReportContent WithUnread(UnreadFacts unread) => this with
    {
        HasUnreadNotes = unread.HasFlag(UnreadFacts.NotesOrGuides),
        HasUnreadCompareLink = unread.HasFlag(UnreadFacts.CompareLink),
        HasReadPublicApi = !unread.HasFlag(UnreadFacts.PublicApi),
    };

    /// <summary>The package's homepage; empty when none is known.</summary>
    public string Homepage { get; init; } = string.Empty;

    /// <summary>One version the scan found between <c>from</c> and <c>to</c>, the to-version included.</summary>
    public sealed record IntermediateVersion(
        string VersionString,
        DateTime ReleasedAt,
        IReadOnlyList<string> ChangelogExcerpts)
    {
        [JsonIgnore]
        public bool HasNotes => ChangelogExcerpts.Any(excerpt => !string.IsNullOrWhiteSpace(excerpt));

        /// <summary>Why the version has no excerpts, from the scan that wrote the report.</summary>
        public string NoNotesReason { get; init; } = string.Empty;

        /// <summary>
        /// Where the version's kept notes can be read in full; empty when unknown, and on rows from before it.
        /// </summary>
        public string NotesUrl { get; init; } = string.Empty;

        /// <summary>The kind of the version's kept notes; null when it has none, and on rows from before it.</summary>
        public EnrichmentKind? NotesKind { get; init; }
    }
}
