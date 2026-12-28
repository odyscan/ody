using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>Each fact a report stores is stated by every <c>report show</c> view, or listed here as left out.</summary>
public sealed class ReportViewFactsTests
{
    private const string DigestText = "digest text";
    private const string DigestJson = "digest JSON";
    private const string FullText = "full text";
    private const string FullJson = "full JSON";

    private static readonly Fact[] Facts =
    [
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.Ecosystem), "nuget"),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.Identifier), "NamedPackage"),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.FromVersion), "1.0.7"),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.ToVersion), "2.0.0"),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.IsSuppressed), "suppressed", DigestText, FullText),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.FreezeNote), "freezefact"),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.GeneratedAt), "2026-05-06", DigestText, FullText),
        Of<ChangeReportRecord>(nameof(ChangeReportRecord.SourceUrls), "https://example.com/changelog"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.ReleasedAt), "2026-01-02"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.ManifestPaths), "src/App.csproj"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.SecurityAdvisories), "GHSA-fact"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.Standing), "delisted"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.MigrationGuides), "https://example.com/guide"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.CompareUrl), "https://example.com/compare"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.PublicApiNotCompared), "comparefact"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.UnreadNotesPages), "https://example.com/notes"),
        Of<ChangeReportContent>(nameof(ChangeReportContent.Homepage), "https://example.com/home"),
        Of<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.VersionString), "1.5.0", DigestText),
        Of<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.ReleasedAt), "2026-03-04", DigestText, DigestJson),
        Of<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.ChangelogExcerpts), "notesfact", DigestText, DigestJson),
        Of<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.NoNotesReason), "reasonfact"),
        Of<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.NotesUrl), "https://example.com/release", DigestText, DigestJson),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.BreakingChanges), "breakingfact"),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.Deprecations), "deprecatedfact"),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.CompatibilityNotes), "compatibilityfact"),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.RemovedApis), "RemovedType"),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.LicenseChange), "BUSL"),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.NewFeatures), "featurefact", DigestText, DigestJson),
        Of<ChangeReportMetadata>(nameof(ChangeReportMetadata.MigrationSteps), "stepfact", DigestText, DigestJson),
    ];

    private static readonly string[] NotShownByThemselves =
    [
        Name<ChangeReportRecord>(nameof(ChangeReportRecord.IntegrationId)),
        Name<ChangeReportRecord>(nameof(ChangeReportRecord.Content)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.Report)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.IntermediateVersions)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.Deprecation)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.HasUnreadNotes)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.HasUnreadCompareLink)),
        Name<ChangeReportContent>(nameof(ChangeReportContent.HasReadPublicApi)),
        Name<ChangeReportContent.IntermediateVersion>(nameof(ChangeReportContent.IntermediateVersion.NotesKind)),
        Name<ChangeReportMetadata>(nameof(ChangeReportMetadata.BreakingChangeVersions)),
        Name<ChangeReportMetadata>(nameof(ChangeReportMetadata.Versions)),
    ];

    [Test]
    [Arguments(DigestText)]
    [Arguments(DigestJson)]
    [Arguments(FullText)]
    [Arguments(FullJson)]
    public async Task View_ReportWithEveryFact_LeavesOutOnlyWhatIsListed(string view)
    {
        var shown = Show(ReportWithEveryFact(), view);

        var missing = Facts.Where(f => !shown.Contains(f.Sample, StringComparison.Ordinal)).Select(f => f.Property);

        var listed = Facts.Where(f => f.LeftOutOf.Contains(view)).Select(f => f.Property);
        await Assert.That(string.Join(", ", missing)).IsEqualTo(string.Join(", ", listed));
    }

    [Test]
    [Arguments(DigestText)]
    [Arguments(DigestJson)]
    [Arguments(FullText)]
    [Arguments(FullJson)]
    public async Task View_ReportWithNoneOfTheFacts_ShowsNoSample(string view)
    {
        var shown = Show(ReportWithoutFacts(), view);

        var present = Facts.Where(f => shown.Contains(f.Sample, StringComparison.Ordinal)).Select(f => f.Property);

        await Assert.That(string.Join(", ", present)).IsEmpty()
            .Because("a sample that every report shows cannot tell whether its fact is missing");
    }

    [Test]
    public async Task Facts_CoverEveryStoredProperty()
    {
        var unlisted = new[] { typeof(ChangeReportRecord), typeof(ChangeReportContent), typeof(ChangeReportContent.IntermediateVersion), typeof(ChangeReportMetadata) }
            .SelectMany(type => type.GetProperties().Where(property => property.CanWrite).Select(property => $"{type.Name}.{property.Name}"))
            .Except([.. Facts.Select(f => f.Property), .. NotShownByThemselves]);

        await Assert.That(string.Join(", ", unlisted)).IsEmpty()
            .Because("a new fact must be stated by each view, or listed as left out of it");
    }

    private static string Show(ChangeReportRecord report, string view) => view switch
    {
        DigestText => report.ToDigestMarkdown("ody report show --full"),
        FullText => report.ToMarkdown(),
        DigestJson => Json(report, ReportBody.Digest),
        _ => Json(report, ReportBody.Markdown),
    };

    private static string Json(ChangeReportRecord report, ReportBody body) =>
        ReportEnvelopeJsonWriter.Build("report show", "/repo", [report], body, includeSummary: false).ToJsonString();

    private static ChangeReportRecord ReportWithoutFacts() =>
        MarkdownReportFormatterSetup.Row("npm", "other", "3.0.0", "3.1.0", new ChangeReportContent(
            DateTime.MinValue, MarkdownReportFormatterSetup.Report("Summary.", Severity.Low), [], [], []));

    private static ChangeReportRecord ReportWithEveryFact()
    {
        var metadata = new ChangeReportMetadata(["breakingfact"], ["deprecatedfact"], ["featurefact"], ["stepfact"])
        {
            CompatibilityNotes = ["compatibilityfact"],
            RemovedApis = [new RemovedApi("RemovedType", [], "lib.dll")],
            LicenseChange = new LicenseChange("MIT", "BUSL"),
        };
        var versionDate = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc);
        var content = new ChangeReportContent(
            new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            new ChangeReportResult("Summary.", Severity.Critical, metadata),
            [
                new ChangeReportContent.IntermediateVersion("1.5.0", versionDate, []) { NoNotesReason = "reasonfact" },
                new ChangeReportContent.IntermediateVersion("2.0.0", versionDate, ["notesfact"]) { NotesUrl = "https://example.com/release" },
            ],
            ["src/App.csproj"],
            [new SecurityAdvisory("GHSA-fact", "High", null, "", "", "")])
        {
            Standing = RegistryStanding.Delisted,
            MigrationGuides = [new MigrationGuide(2, "https://example.com/guide")],
            CompareUrl = "https://example.com/compare",
            PublicApiNotCompared = "comparefact",
            UnreadNotesPages = ["https://example.com/notes"],
            Homepage = "https://example.com/home",
        };
        return MarkdownReportFormatterSetup.Row("nuget", "NamedPackage", "1.0.7", "2.0.0", content) with
        {
            IsSuppressed = true,
            FreezeNote = "freezefact",
            GeneratedAt = new DateTime(2026, 5, 6, 0, 0, 0, DateTimeKind.Utc),
            SourceUrls = ["https://example.com/changelog"],
        };
    }

    private static Fact Of<T>(string property, string sample, params string[] leftOutOf) => new(Name<T>(property), sample, leftOutOf);

    private static string Name<T>(string property) => $"{typeof(T).Name}.{property}";

    /// <summary>A stored property, text that only it puts into a view, and the views that leave it out.</summary>
    private sealed record Fact(string Property, string Sample, string[] LeftOutOf);
}
