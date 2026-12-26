using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Handoff;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Commands.Scan;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Handoff;

/// <summary>Tests the document directly, where the date and scope can be pinned.</summary>
public sealed class HandoffDocumentTests
{
    private static readonly DateTime PreparedAt = new(2026, 9, 8, 14, 30, 0, DateTimeKind.Utc);

    [Test]
    public async Task Build_NoReports_SaysNothingToHandOff()
    {
        var document = Build([]);

        await Assert.That(document.Text.Trim()).IsEqualTo(HandoffDocument.NothingToHandOff);
    }

    [Test]
    public async Task Build_PreambleNamesTheDateInUtcTheUnrestrictedScopeAndTheDrillDown()
    {
        var document = Build([Report("nuget", "Polly")]);

        await Assert.That(document.Text).StartsWith("# Handoff: 1 open report");
        await Assert.That(document.Text).Contains("Prepared by `ody handoff` on 2026-09-08 UTC for every integration.");
        await Assert.That(document.Text).Contains("`ody report show`");
    }

    [Test]
    public async Task Build_NarrowedScope_NamesBothAxesEscaped()
    {
        var document = HandoffDocument.Build([Report("npm", "polly")], new DiscoveryFilter(["npm"], "pol*"), includeSuppressed: false, PreparedAt, Ody);

        await Assert.That(document.Text).Contains(@"for ecosystem npm, identifier pol\*.");
    }

    [Test]
    public async Task Build_SeveralPatterns_NamesEveryPatternEscaped()
    {
        var document = HandoffDocument.Build([Report("nuget", "Polly")], new DiscoveryFilter([], "pol*", "serilog"), includeSuppressed: false, PreparedAt, Ody);

        await Assert.That(document.Text).Contains(@"for identifier pol\* or serilog.");
    }

    [Test]
    public async Task Build_SuppressedReport_CountsInTheTitleAndMarksItsEntry()
    {
        var document = Build([Report("nuget", "Floating"), Report("nuget", "Exact", suppressed: true)]);

        await Assert.That(document.Text).StartsWith("# Handoff: 2 open reports (1 suppressed)");
        await Assert.That(document.Text).Contains("\n## nuget Exact 1.0.0 → 2.0.0 · Low (suppressed)\n");
    }

    [Test]
    public async Task Build_StyledForATerminal_ColorsWhatOdyWroteAndLeavesNoMarkers()
    {
        var advisory = new SecurityAdvisory("GHSA-29mw-wpgm-hmr9", "7.5", 7.5, "", "", "");
        var report = Report("npm", "lodash", Severity.Critical, breaking: ["drops `_.pluck`"], advisories: [advisory], suppressed: true);

        var handoff = TerminalMarkdown.Render(Build([report]).Text);
        var digest = TerminalMarkdown.Render(report.ToDigestMarkdown("ody report show --full"));

        await Assert.That(handoff).Contains(Ink.Critical.Ansi("Critical")).And.Contains($"advisory {Ink.Error.Ansi(advisory.Id)} (High)")
            .And.Contains(Ink.Accent.Ansi("ody report show npm:lodash"));
        await Assert.That(digest).Contains($"{Ink.Strong.Ansi("Severity:")} {Ink.Critical.Ansi("Critical")}").And.Contains(Ink.Error.Ansi(advisory.Id));
        await Assert.That(ScanColorTests.WithoutColor(handoff + digest)).DoesNotContain("**").And.DoesNotContain("# ")
            .Because("the renderer knows only the shapes these two commands write, so it is checked against what they write");
    }

    [Test]
    public async Task Build_Entry_SaysWhyInOneLineThenHowToDrillIn()
    {
        var report = Report("npm", "aws-sdk", advisories: [new SecurityAdvisory("GHSA-abcd", "7.5", 7.5, "", "", "")], transitive: true);
        report = report with
        {
            Content = report.Content with
            {
                Report = new ChangeReportResult("Summary.", Severity.Critical,
                    new ChangeReportMetadata(["drops v2 clients", "renames S3"], ["old auth"], [], [])
                    {
                        CompatibilityNotes = ["Install size grows from 1 MB to 2 MB (+100%)."],
                    }),
            },
        };

        var document = Build([report]);

        await Assert.That(document.Text).Contains(
            "\n## npm aws-sdk 1.0.0 → 2.0.0 · Critical\n"
            + "advisory GHSA-abcd (High), 2 breaking changes (2.0.0), 1 deprecation, 1 compatibility note, transitive\n"
            + "→ `ody report show npm:aws-sdk`\n");
    }

    [Test]
    [Arguments(1, 0, "1 type")]
    [Arguments(2, 1, "1 import path and 2 types")]
    [Arguments(0, 2, "2 import paths")]
    public async Task Build_OnlyRemovedApis_CountsThemAndKeepsTheEntryOverTheLimit(int types, int paths, string expected)
    {
        RemovedApi[] removed =
        [
            .. Enumerable.Repeat(new RemovedApi("test/path", [], "path.d.ts") { IsImportPath = true }, paths),
            .. Enumerable.Repeat(new RemovedApi("NUnit.Framework.List", [], "lib/net8.0/nunit.framework.dll"), types),
        ];
        var report = Report("nuget", "NUnit", Severity.Critical);
        report = report with
        {
            Content = report.Content with
            {
                Report = report.Content.Report with
                {
                    Metadata = new ChangeReportMetadata([], [], [], []) { RemovedApis = removed },
                },
            },
        };

        var document = Build([.. Enumerable.Range(0, 300).Select(i => Report("npm", $"upgrade-{i:D3}")), report]);

        await Assert.That(document.Text).Contains($"\n## nuget NUnit 1.0.0 → 2.0.0 · Critical\nAPI removed from {expected}\n");
    }

    [Test]
    public async Task Build_ManyBreakingVersions_NamesTheNewestFive()
    {
        string[] versions = ["1.1.0", "1.2.0", "1.3.0", "1.4.0", "1.5.0", "1.6.0", "2.0.0"];
        var report = Report("npm", "chalk", Severity.Critical, breaking: [.. versions.Select(v => $"Breaks in {v}")]);
        report = report with
        {
            Content = report.Content with
            {
                IntermediateVersions = [.. versions.Select(v => new ChangeReportContent.IntermediateVersion(v, DateTime.MinValue, [$"### Breaking Changes\n- Breaks in {v}"]))],
            },
        };

        var document = Build([report]);

        await Assert.That(document.Text).Contains("7 breaking changes (2.0.0, 1.6.0, 1.5.0, 1.4.0, 1.3.0, …)\n");
        await Assert.That(document.Entries[0].BreakingVersions.Count).IsEqualTo(7);
    }

    [Test]
    public async Task Build_EntryWithNothingToFlag_SaysSo()
    {
        var document = Build([Report("nuget", "Polly")]);

        await Assert.That(document.Text).Contains("\n## nuget Polly 1.0.0 → 2.0.0 · Low\nno known breaking change\n");
    }

    [Test]
    public async Task Build_CurrentVersionReport_HeadsWithTheOneVersion()
    {
        var report = Report("nuget", "Polly") with { ToVersion = "1.0.0" };

        var document = Build([report]);

        await Assert.That(document.Text).Contains("\n## nuget Polly 1.0.0 · Low\n");
    }

    [Test]
    public async Task Build_FewReports_KeepsEveryEntryAndNoTail()
    {
        var document = Build([Report("nuget", "Polly"), Report("npm", "zod")]);

        await Assert.That(document.Entries.Count).IsEqualTo(2);
        await Assert.That(document.Shrunk).IsEmpty();
        await Assert.That(document.Text).DoesNotContain("with no known breaking change:");
    }

    [Test]
    public async Task Build_OneHundredFiftyReports_StaysUnderTheLimitAndKeepsEveryFinding()
    {
        var findings = Enumerable.Range(0, 20)
            .Select(i => i % 2 == 0
                ? Report("npm", $"breaking-{i:D3}", Severity.Critical, breaking: ["removed an API"])
                : Report("npm", $"advisory-{i:D3}", advisories: [new SecurityAdvisory($"GHSA-{i:D3}", "High", null, "", "", "")]));
        var upgrades = Enumerable.Range(0, 130).Select(i => Report("npm", $"upgrade-{i:D3}", Severity.Medium));

        var document = Build([.. findings, .. upgrades]);

        await Assert.That(Tokens(document.Text)).IsLessThanOrEqualTo(HandoffDocument.TokenLimit);
        await Assert.That(document.Entries.Count(e => !e.CanShrink)).IsEqualTo(20);
        await Assert.That(document.Shrunk).IsNotEmpty();
        await Assert.That(document.Text).Contains($"\n+{document.Shrunk.Count} upgrades with no known breaking change: npm:upgrade-");
    }

    [Test]
    public async Task Build_TooManyNamesForTheTail_CountsTheRest()
    {
        var upgrades = Enumerable.Range(0, 2000).Select(i => Report("npm", $"upgrade-with-a-long-name-{i:D4}"));

        var document = Build([.. upgrades]);

        await Assert.That(Tokens(document.Text)).IsLessThanOrEqualTo(HandoffDocument.TokenLimit);
        await Assert.That(Tokens(document.Text)).IsGreaterThan(HandoffDocument.TokenLimit - 20)
            .Because("the closing line names upgrades until the room runs out");
        await Assert.That(document.Text).Contains(" more; `ody handoff --json` lists them.\n");
    }

    [Test]
    public async Task Build_FindingsAloneOverTheLimit_KeepsThemAll()
    {
        var findings = Enumerable.Range(0, 200)
            .Select(i => Report("npm", $"breaking-{i:D3}", Severity.Critical, breaking: ["removed an API"]));

        var document = Build([.. findings]);

        await Assert.That(document.Entries.Count).IsEqualTo(200);
        await Assert.That(document.Shrunk).IsEmpty();
    }

    [Test]
    public async Task Build_ScopedOverflow_TheHintKeepsTheScopeAndAll()
    {
        var upgrades = Enumerable.Range(0, 2000).Select(i => Report("npm", $"upgrade-with-a-long-name-{i:D4}"));

        var document = HandoffDocument.Build([.. upgrades], new DiscoveryFilter(["npm"], "up*"), includeSuppressed: true, PreparedAt, Ody);

        await Assert.That(document.Text).Contains("`ody handoff --json -e npm -i 'up*' --all` lists them.");
    }

    [Test]
    public async Task Build_FindingsFillTheLimit_OneShrunkUpgradeIsCountedInAShortLine()
    {
        var findings = Enumerable.Range(0, 200)
            .Select(i => Report("npm", $"breaking-{i:D3}", Severity.Critical, breaking: ["removed an API"]));

        var document = Build([.. findings, Report("npm", "zod")]);

        await Assert.That(document.Shrunk.Count).IsEqualTo(1);
        await Assert.That(document.Text).EndsWith("\n+1 upgrade with no known breaking change; `ody handoff --json` lists them.\n");
    }

    [Test]
    public async Task Build_CurrentVersionReportsOverTheLimit_KeepTheirEntries()
    {
        var notices = Enumerable.Range(0, 300).Select(i => Report("npm", $"deprecated-{i:D3}") with { ToVersion = "1.0.0" });

        var document = Build([.. notices]);

        await Assert.That(document.Entries.Count).IsEqualTo(300);
        await Assert.That(document.Shrunk).IsEmpty();
    }

    [Test]
    public async Task Build_UnsafeNameOverTheLimit_KeepsItsEntry()
    {
        var upgrades = Enumerable.Range(0, 300).Select(i => Report("npm", $"upgrade-{i:D3}"));

        var document = Build([.. upgrades, Report("npm", "x; echo hi")]);

        await Assert.That(document.Shrunk).IsNotEmpty();
        await Assert.That(document.Shrunk.Select(e => e.Report.Identifier)).DoesNotContain("x; echo hi")
            .Because("the closing line has no room to say the name is unsafe");
        await Assert.That(document.Entries.Select(e => e.Report.Identifier)).Contains("x; echo hi");
    }

    [Test]
    public async Task Build_ManyAdvisories_StillNamesTheBreakingVersions()
    {
        SecurityAdvisory[] advisories = [.. Enumerable.Range(0, 35).Select(i => new SecurityAdvisory($"GHSA-{i:D3}", "Low", null, "", "", ""))];

        var document = Build([Report("npm", "aws-sdk", Severity.Critical, breaking: ["drops v2 clients"], advisories: advisories)]);

        await Assert.That(document.Text).Contains(", 1 breaking change (2.0.0)\n");
        await Assert.That(document.Entries[0].BreakingVersions).IsEquivalentTo(["2.0.0"]);
    }

    [Test]
    public async Task Build_PackagesSharingGuides_ShowEachGuideOnceBeforeTheEntries()
    {
        MigrationGuide[] guides = [Guide(17), Guide(18)];
        var document = Build(
        [
            WithGuides(Report("npm", "@angular/core"), guides),
            WithGuides(Report("npm", "@angular/forms"), guides),
            Report("npm", "zod"),
        ]);

        await Assert.That(document.Text).Contains(
            "\n## Migration guides\n"
            + "- 17: `https://example.test/v17.md` (2 packages: npm:@angular/core, npm:@angular/forms)\n"
            + "- 18: `https://example.test/v18.md` (2 packages: npm:@angular/core, npm:@angular/forms)\n"
            + "\n## npm @angular/core ");
        await Assert.That(document.Text).Contains(
            " UTC for every integration. Migration guides come first, by the major version they move to; "
            + "`ody handoff --json` names every package a guide applies to. Each entry below ");
    }

    [Test]
    public async Task Build_TwoReportsForOnePackage_NameItOnceOnTheGuide()
    {
        var report = WithGuides(Report("npm", "zod"), Guide(2));

        var document = Build([report, report with { FromVersion = "1.5.0" }]);

        await Assert.That(document.Text).Contains("\n- 2: `https://example.test/v2.md` (npm:zod)\n");
    }

    [Test]
    public async Task Build_GuideForManyPackages_NamesThreeAndCountsTheRest()
    {
        var document = Build([.. Enumerable.Range(1, 12).Select(i => WithGuides(Report("npm", $"pkg-{i}"), Guide(17)))]);

        await Assert.That(document.Text).Contains("(12 packages: npm:pkg-1, npm:pkg-2, npm:pkg-3, …)\n");
        await Assert.That(document.Guides[0].Packages.Count).IsEqualTo(12);
    }

    [Test]
    public async Task Build_GuideNamingNoMajor_ShowsADash()
    {
        var document = Build([WithGuides(Report("npm", "zod"), new MigrationGuide(null, "https://example.test/MIGRATION.md"))]);

        await Assert.That(document.Text).Contains("\n- —: `https://example.test/MIGRATION.md` (npm:zod)\n");
    }

    [Test]
    public async Task Build_MoreGuidesThanShown_CountsTheRestAndStaysUnderTheLimit()
    {
        var document = Build([.. Enumerable.Range(1, 300).Select(i => WithGuides(Report("npm", $"pkg-{i}"), Guide(i)))]);

        await Assert.That(document.Text).Contains("\n- 10: ");
        await Assert.That(document.Text).DoesNotContain("\n- 11: ");
        await Assert.That(document.Text).Contains("\n+290 more guides; `ody handoff --json` lists them.\n");
        await Assert.That(document.Guides.Count).IsEqualTo(300);
        await Assert.That(Tokens(document.Text)).IsLessThanOrEqualTo(HandoffDocument.TokenLimit);
    }

    [Test]
    public async Task Build_NoGuides_ShowsNoEmptyHeading()
    {
        var document = Build([Report("nuget", "Polly")]);

        await Assert.That(document.Text).DoesNotContain("igration guide");
    }

    private static MigrationGuide Guide(int major) => new(major, $"https://example.test/v{major}.md");

    private static ChangeReportRecord WithGuides(ChangeReportRecord report, params MigrationGuide[] guides) =>
        report with { Content = report.Content with { MigrationGuides = guides } };

    private static int Tokens(string text) => (text.Length + 3) / 4;

    private static HandoffDocument Build(IReadOnlyList<ChangeReportRecord> reports) =>
        HandoffDocument.Build(reports, DiscoveryFilter.None, includeSuppressed: false, PreparedAt, Ody);

    private static ChangeReportRecord Report(
        string ecosystem,
        string identifier,
        Severity severity = Severity.Low,
        string[]? breaking = null,
        SecurityAdvisory[]? advisories = null,
        bool suppressed = false,
        bool transitive = false) => new()
        {
            IntegrationId = transitive ? null : Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = identifier,
            FromVersion = "1.0.0",
            ToVersion = "2.0.0",
            IsSuppressed = suppressed,
            FreezeNote = suppressed ? "frozen, no advisory" : "",
            GeneratedAt = PreparedAt,
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("Summary.", severity, new ChangeReportMetadata(breaking ?? [], [], [], [])),
                [],
                [],
                advisories ?? []),
        };

    private static string Ody(string command) => $"ody {command}";
}
