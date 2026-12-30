using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterSectionTests
{
    [Test]
    public async Task ToMarkdown_IncludesHeaderWithEcosystemAndPackageAndUpgradeArrow()
    {
        var markdown = Row(
            "nuget", "FluentValidation", "12.1.1", "12.3.0",
            new ChangeReportContent(
                new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Medium, upgrade 12.1.1 → 12.3.0",
                    Severity: Severity.Medium,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("# nuget · FluentValidation");
        await Assert.That(markdown).Contains("12.1.1 → 12.3.0");
        await Assert.That(markdown).Contains("**Severity:** Medium");
        await Assert.That(markdown).Contains("Released: 2026-03-04");
    }

    [Test]
    public async Task ToMarkdown_WithManifestPaths_RendersDeclaredInLine()
    {
        var markdown = Row(
            "nuget", "Polly", "8.4.1", "8.5.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(
                    Summary: "Severity: Low",
                    Severity: Severity.Low,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                [],
                ["Directory.Packages.props", "src/App.csproj"],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("**Declared in:** Directory.Packages.props, src/App.csproj");
    }

    [Test]
    public async Task ToMarkdown_ATransitiveReport_NamesItsLockFilesAndHowToFixIt()
    {
        var report = new ChangeReportRecord
        {
            IntegrationId = null,
            Ecosystem = "npm",
            Identifier = "minimist",
            FromVersion = "1.2.5",
            ToVersion = "1.2.5",
            GeneratedAt = DateTime.UtcNow,
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("Summary.", Severity.Critical, new ChangeReportMetadata([], [], [], [])),
                [],
                ["web/package-lock.json", "api/pnpm-lock.yaml"],
                [new SecurityAdvisory("GHSA-1", "CRITICAL", null, "Proto pollution.", "1.2.6", "https://osv.dev/GHSA-1")]),
        };

        var markdown = report.ToMarkdown();

        await Assert.That(markdown).Contains("**Resolved in:** web/package-lock.json, api/pnpm-lock.yaml");
        await Assert.That(markdown).DoesNotContain("Declared in");
        await Assert.That(markdown).DoesNotContain("overrides the freeze");
        await Assert.That(markdown).Contains("## How to fix");
        await Assert.That(markdown).Contains("npm update minimist");
        await Assert.That(markdown).Contains("pnpm update minimist");
        await Assert.That(markdown).Contains("overrides");
        await Assert.That(markdown).Contains("npm explain minimist");
    }

    [Test]
    public async Task ToMarkdown_AVersionBothDeclaredAndLocked_SaysHowToChangeEachKindOfFile()
    {
        var content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", Severity.High, new ChangeReportMetadata([], [], [], [])),
            [],
            ["b/b.csproj", "c/packages.lock.json"],
            [new SecurityAdvisory("GHSA-1", "HIGH", null, "DoS.", "13.0.2", "https://osv.dev/GHSA-1")]);
        var report = Row("nuget", "Newtonsoft.Json", "13.0.1", "13.0.1", content) with { IntegrationId = null };

        var markdown = report.ToMarkdown();

        await Assert.That(markdown).Contains("**Declared in:** b/b.csproj\n**Resolved in:** c/packages.lock.json\n");
        await Assert.That(markdown).Contains("Change the version in the manifests above.");
        await Assert.That(markdown).Contains("dotnet restore --force-evaluate");
        await Assert.That(markdown).Contains("Fixed in: 13.0.2");
        await Assert.That(markdown).DoesNotContain("overrides the freeze");
    }

    [Test]
    public async Task ToMarkdown_AnotherDeclaredVersionWithNoLockFile_GivesNoLockFileSteps()
    {
        var content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", Severity.High, new ChangeReportMetadata([], [], [], [])),
            [],
            ["b/b.csproj"],
            []);

        var markdown = (Row("nuget", "Newtonsoft.Json", "13.0.1", "13.0.1", content) with { IntegrationId = null }).ToMarkdown();

        await Assert.That(markdown).Contains("**Declared in:** b/b.csproj");
        await Assert.That(markdown).DoesNotContain("How to fix").And.DoesNotContain("Resolved in");
    }

    [Test]
    public async Task ToMarkdown_ATransitiveReportWithAnUnsafeName_GivesNoFixCommand()
    {
        var content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", Severity.Critical, new ChangeReportMetadata([], [], [], [])),
            [],
            ["package-lock.json"],
            []);
        var report = Row("npm", "x; echo hi", "1.2.5", "1.2.5", content) with { IntegrationId = null };

        var markdown = report.ToMarkdown();

        await Assert.That(markdown).Contains(
            "## How to fix\n\nNo command for the fix: the package name is not safe to paste into a shell.\n");
        await Assert.That(markdown).DoesNotContain("npm update").And.DoesNotContain("npm explain");
    }

    [Test]
    public async Task ToMarkdown_ANuGetTransitiveReport_PointsAtTransitivePinning()
    {
        var report = new ChangeReportRecord
        {
            IntegrationId = null,
            Ecosystem = "nuget",
            Identifier = "System.Text.Json",
            FromVersion = "8.0.0",
            ToVersion = "8.0.0",
            GeneratedAt = DateTime.UtcNow,
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("Summary.", Severity.High, new ChangeReportMetadata([], [], [], [])),
                [],
                ["src/App/packages.lock.json"],
                [new SecurityAdvisory("GHSA-2", "HIGH", null, "DoS.", "8.0.5", "https://osv.dev/GHSA-2")]),
        };

        var markdown = report.ToMarkdown();

        await Assert.That(markdown).Contains("dotnet restore --force-evaluate");
        await Assert.That(markdown).Contains("CentralPackageTransitivePinningEnabled");
        await Assert.That(markdown).Contains("dotnet nuget why");
    }

    [Test]
    public async Task ToMarkdown_WithoutManifestPaths_OmitsDeclaredInLine()
    {
        var markdown = Row(
            "nuget", "Polly", "8.4.1", "8.5.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(
                    Summary: "Severity: Low",
                    Severity: Severity.Low,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).DoesNotContain("**Declared in:**");
    }

    [Test]
    public async Task ToMarkdown_WithBreakingChanges_RendersBreakingChangesSection()
    {
        var markdown = Row(
            "npm", "react", "18.2.0", "19.0.0",
            new ChangeReportContent(
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Critical, upgrade 18.2.0 → 19.0.0, 1 breaking change(s)",
                    Severity: Severity.Critical,
                    Metadata: new ChangeReportMetadata(
                        BreakingChanges: new[] { "BREAKING: removed forwardRef." },
                        Deprecations: [],
                        NewFeatures: [],
                        MigrationSteps: [])),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("## Breaking changes");
        await Assert.That(markdown).Contains("- BREAKING: removed forwardRef.");
    }

    [Test]
    public async Task ToMarkdown_WithLicenseChange_StatesBothLicensesInTheHeader()
    {
        var markdown = Row(
            "npm", "left-pad", "1.0.0", "1.1.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(
                    "Severity: Medium, upgrade 1.0.0 → 1.1.0",
                    Severity.Medium,
                    new ChangeReportMetadata([], [], [], []) { LicenseChange = new LicenseChange("MIT", "Apache-2.0") }),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("**License:** MIT → Apache-2.0\n");
        await Assert.That(markdown.IndexOf("**License:**", StringComparison.Ordinal))
            .IsLessThan(markdown.IndexOf("Severity: Medium, upgrade", StringComparison.Ordinal));
    }

    [Test]
    public async Task ToMarkdown_WithCompatibilityNotes_RendersTheirSectionAfterDeprecations()
    {
        var markdown = Row(
            "npm", "request", "2.87.0", "2.88.2",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(
                    "Severity: Medium, upgrade 2.87.0 → 2.88.2",
                    Severity.Medium,
                    new ChangeReportMetadata([], ["Old option."], [], [])
                    {
                        CompatibilityNotes = ["2.88.2 is deprecated by its registry."],
                    }),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("## Compatibility notes\n- 2.88.2 is deprecated by its registry.");
        await Assert.That(markdown.IndexOf("## Compatibility notes", StringComparison.Ordinal))
            .IsGreaterThan(markdown.IndexOf("## Deprecations", StringComparison.Ordinal));
    }

    [Test]
    public async Task ToMarkdown_WithNewFeaturesAndDeprecationsAndMigrationSteps_RendersAllSections()
    {
        var markdown = Row(
            "nuget", "Polly", "8.0.0", "8.4.0",
            new ChangeReportContent(
                new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Medium, upgrade 8.0.0 → 8.4.0, 2 new feature(s)",
                    Severity: Severity.Medium,
                    Metadata: new ChangeReportMetadata(
                        BreakingChanges: [],
                        Deprecations: new[] { "deprecated UseLegacyJitter." },
                        NewFeatures: new[] { "added ResiliencePipeline.", "new TimeProvider hook." },
                        MigrationSteps: new[] { "migrate from Policy<T> to ResiliencePipeline<T>." })),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("## Deprecations");
        await Assert.That(markdown).Contains("- deprecated UseLegacyJitter.");
        await Assert.That(markdown).Contains("## New features");
        await Assert.That(markdown).Contains("- added ResiliencePipeline.");
        await Assert.That(markdown).Contains("- new TimeProvider hook.");
        await Assert.That(markdown).Contains("## Migration steps");
        await Assert.That(markdown).Contains(
            "- " + "migrate from Policy<T> to ResiliencePipeline<T>.".EscapeMarkdownInline())
            .Because("unescaped, \"<T>\" is an unknown HTML tag that a renderer hides");
    }

    [Test]
    public async Task ToMarkdown_WithNoChangeDetails_RendersOnlyHeaderAndSummary()
    {
        var markdown = Row(
            "nuget", "FluentValidation", "12.1.1", "12.1.2",
            new ChangeReportContent(
                new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Low, upgrade 12.1.1 → 12.1.2",
                    Severity: Severity.Low,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).DoesNotContain("## Breaking changes");
        await Assert.That(markdown).DoesNotContain("## Deprecations");
        await Assert.That(markdown).DoesNotContain("## New features");
        await Assert.That(markdown).DoesNotContain("## Migration steps");
        await Assert.That(markdown).Contains("**Severity:** Low");
    }

    [Test]
    public async Task ToMarkdown_WithMultipleIntermediateVersions_RendersVersionsInThisUpgradeSection()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "8.4.1",
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new[] { "patch: small bugfix." }),
            new ChangeReportContent.IntermediateVersion(
                "8.5.0",
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                new[] { "feat: ResiliencePipeline timeouts." }),
            new ChangeReportContent.IntermediateVersion(
                "8.6.0",
                new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                Array.Empty<string>()),
        };

        var markdown = Row(
            "nuget", "Polly", "8.4.0", "8.6.0",
            new ChangeReportContent(
                new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Medium, upgrade 8.4.0 → 8.6.0",
                    Severity: Severity.Medium,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("## Versions in this upgrade");
        await Assert.That(markdown).Contains("### 8.4.1");
        await Assert.That(markdown).Contains("### 8.5.0");
        await Assert.That(markdown).Contains("### 8.6.0");
        await Assert.That(markdown).Contains("patch: small bugfix.");
        await Assert.That(markdown).Contains("feat: ResiliencePipeline timeouts.");
    }

    [Test]
    public async Task ToMarkdown_WithSingleIntermediateVersion_OmitsRollupSection()
    {
        var single = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "8.5.0",
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                Array.Empty<string>()),
        };

        var markdown = Row(
            "nuget", "Polly", "8.4.0", "8.5.0",
            new ChangeReportContent(
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: "Severity: Low, upgrade 8.4.0 → 8.5.0",
                    Severity: Severity.Low,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                single,
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).DoesNotContain("## Versions in this upgrade");
    }

    [Test]
    public async Task ToMarkdown_AVersionWithANotesLink_ListsItUnderThatVersionOnly()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion("8.4.1", DateTime.MinValue, ["patch: small bugfix."]),
            new ChangeReportContent.IntermediateVersion("8.5.0", DateTime.MinValue, ["feat: timeouts."])
            {
                NotesUrl = "https://example.test/8.5.0",
            },
        };

        var markdown = Row("nuget", "Polly", "8.4.0", "8.5.0", Content(intermediates)).ToMarkdown();

        var underTheVersion = markdown[markdown.IndexOf("### 8.5.0", StringComparison.Ordinal)..];
        await Assert.That(underTheVersion).Contains("Release notes: `https://example.test/8.5.0`");
        await Assert.That(markdown.Split("Release notes:").Length).IsEqualTo(2);
    }

    [Test]
    public async Task ToMarkdown_ASingleVersionWithANotesLink_ListsItInTheHeader()
    {
        var single = new ChangeReportContent.IntermediateVersion("8.5.0", DateTime.MinValue, [])
        {
            NotesUrl = "https://example.test/8.5.0",
        };

        var markdown = Row("nuget", "Polly", "8.4.0", "8.5.0", Content([single])).ToMarkdown();

        await Assert.That(markdown).Contains("Release notes: `https://example.test/8.5.0`");
    }

    [Test]
    public async Task ToMarkdown_WithMinValueReleaseDate_OmitsReleasedLine()
    {
        var markdown = Row(
            "nuget", "FluentValidation", "12.1.1", "12.3.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult(
                    Summary: "Severity: Medium, upgrade 12.1.1 → 12.3.0",
                    Severity: Severity.Medium,
                    Metadata: new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).DoesNotContain("Released:");
        await Assert.That(markdown).DoesNotContain("0001");
    }

    private static ChangeReportContent Content(ChangeReportContent.IntermediateVersion[] versions) =>
        new(
            DateTime.MinValue,
            new ChangeReportResult(
                Summary: "Severity: Low, upgrade 8.4.0 → 8.5.0",
                Severity: Severity.Low,
                Metadata: new ChangeReportMetadata([], [], [], [])),
            versions,
            [],
            []);
}
