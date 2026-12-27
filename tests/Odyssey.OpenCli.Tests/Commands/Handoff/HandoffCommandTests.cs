using System.Text.Json;
using System.Text.RegularExpressions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Tests.Commands.Report;

namespace Odyssey.OpenCli.Tests.Commands.Handoff;

public sealed class HandoffCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;

    public HandoffCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-handoff");
        _repoRoot = _temp.Root;
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Handoff_HelpFlag_ListsScopeAndAllOptions()
    {
        var (exit, stdout, _) = await InvokeAsync("handoff", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--path");
        await Assert.That(stdout).Contains("--ecosystem");
        await Assert.That(stdout).Contains("--identifier");
        await Assert.That(stdout).Contains("--all");
    }

    [Test]
    public async Task Handoff_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-handoff-missing-" + Guid.NewGuid().ToString("N"));

        var (exit, _, stderr) = await InvokeAsync("handoff", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task Handoff_NoWorkspaceYet_SaysNothingToHandOffWithoutCreatingOne()
    {
        var (exit, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout.Trim()).IsEqualTo("Nothing to hand off.");
        await Assert.That(Directory.Exists(_temp.Workspace.WorkspaceDirectory)).IsFalse();
    }

    [Test]
    public async Task Handoff_RendersAnIndexWithOneEntryPerReport()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new()
        {
            Severity = "Medium",
        });

        var (exit, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).StartsWith("# Handoff: 1 open report\n");
        await Assert.That(stdout).Contains("Prepared by `ody handoff` on ");
        await Assert.That(stdout).Contains(" UTC for every integration.");
        await Assert.That(stdout).Contains("`ody-apply`");
        await Assert.That(stdout).Contains(
            "\n## nuget FluentValidation 12.1.1 → 12.3.0 · Medium\n"
            + "1 breaking change (12.3.0)\n"
            + $"→ `ody report show nuget:FluentValidation --path {_repoRoot}`\n");
        await Assert.That(stdout).DoesNotContain("removed legacy API")
            .Because("the index names how many changes break, and the digest says which");
    }

    [Test]
    public async Task Handoff_OrdersBySeverityThenEcosystemThenIdentifier()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Zeta", ("1.0.0", "2.0.0"), new() { Severity = "Low" });
        await ReportRows.SeedAsync(_repoRoot, "npm", "beta", ("1.0.0", "2.0.0"), new() { Severity = "Low" });
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Alpha", ("1.0.0", "2.0.0"), new() { Severity = "Critical" });

        var (_, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot);

        var alpha = stdout.IndexOf("## nuget Alpha ", StringComparison.Ordinal);
        var beta = stdout.IndexOf("## npm beta ", StringComparison.Ordinal);
        var zeta = stdout.IndexOf("## nuget Zeta ", StringComparison.Ordinal);
        await Assert.That(alpha).IsLessThan(beta);
        await Assert.That(beta).IsLessThan(zeta);
    }

    [Test]
    public async Task Handoff_AdvisoriesOutrankChangeSeverityAndEachOtherByBand()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Breaking", ("1.0.0", "2.0.0"), new() { Severity = "Critical" });
        await ReportRows.SeedAsync(
            _repoRoot, "nuget", "LowCve", ("1.0.0", "1.0.1"), new()
            {
                Severity = "Low",
                Advisories = [new SecurityAdvisory("GHSA-low", "Low", null, "", "", "")],
            });
        await ReportRows.SeedAsync(
            _repoRoot, "nuget", "HighCve", ("1.0.0", "1.0.1"), new()
            {
                Severity = "Low",
                Advisories = [new SecurityAdvisory("GHSA-high", "9.8", 9.8, "", "", "")],
            });

        var (_, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot);

        var high = stdout.IndexOf("## nuget HighCve ", StringComparison.Ordinal);
        var low = stdout.IndexOf("## nuget LowCve ", StringComparison.Ordinal);
        var breaking = stdout.IndexOf("## nuget Breaking ", StringComparison.Ordinal);
        await Assert.That(high).IsLessThan(low);
        await Assert.That(low).IsLessThan(breaking);
    }

    [Test]
    public async Task Handoff_ScopeNarrowsTheDocument()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (_, stdout, _) = await InvokeAsync("handoff", "-e", "npm", "-i", "pol*", "--path", _repoRoot);

        await Assert.That(stdout).Contains("## npm Polly ");
        await Assert.That(stdout).DoesNotContain("## nuget Polly ");
        await Assert.That(stdout).Contains(@"for ecosystem npm, identifier pol\*")
            .Because("the glob is inline-escaped like every other value that lands in prose");
    }

    [Test]
    public async Task Handoff_SuppressedReports_OnlyUnderAllAndMarked()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Floating", ("1.0.0", "1.1.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Exact", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (_, withoutAll, _) = await InvokeAsync("handoff", "--path", _repoRoot);
        var (_, withAll, _) = await InvokeAsync("handoff", "--all", "--path", _repoRoot);

        await Assert.That(withoutAll).StartsWith("# Handoff: 1 open report\n");
        await Assert.That(withoutAll).DoesNotContain("## nuget Exact ");
        await Assert.That(withAll).StartsWith("# Handoff: 2 open reports (1 suppressed)\n");
        await Assert.That(withAll).Contains("\n## nuget Exact 2.0.0 → 2.1.0 · Low (suppressed)\n");
        await Assert.That(withAll).Contains("\n## nuget Floating 1.0.0 → 1.1.0 · Low\n");
    }

    [Test]
    public async Task Handoff_JsonMode_EmitsListRowsPlusWhyAndTheDrillDown()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new()
        {
            Severity = "Medium",
            Advisories = [new SecurityAdvisory("GHSA-high", "9.8", 9.8, "", "", "")],
        });
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Frozen", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (exit, stdout, _) = await InvokeAsync("handoff", "--all", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("handoff");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(Path.GetFullPath(_repoRoot));
        await Assert.That(root.GetProperty("summary").GetProperty("total").GetInt32()).IsEqualTo(2);
        await Assert.That(root.GetProperty("summary").GetProperty("suppressed").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("more").GetProperty("count").GetInt32()).IsEqualTo(0);
        var report = root.GetProperty("reports")[0];
        await Assert.That(report.GetProperty("package").GetString()).IsEqualTo("FluentValidation");
        await Assert.That(report.GetProperty("severity").GetString()).IsEqualTo("Critical")
            .Because("the advisory is worse than the report's own Medium");
        await Assert.That(report.GetProperty("status").GetString()).IsEqualTo("active");
        await Assert.That(report.GetProperty("advisories")[0].GetProperty("id").GetString()).IsEqualTo("GHSA-high");
        await Assert.That(report.GetProperty("advisories")[0].GetProperty("severity").GetString()).IsEqualTo("Critical");
        await Assert.That(report.GetProperty("breakingChanges").GetProperty("count").GetInt32()).IsEqualTo(1);
        await Assert.That(report.GetProperty("breakingChanges").GetProperty("versions")[0].GetString()).IsEqualTo("12.3.0");
        await Assert.That(report.GetProperty("show").GetString()).IsEqualTo($"ody report show nuget:FluentValidation --path {_repoRoot}");
        await Assert.That(report.TryGetProperty("markdown", out _)).IsFalse()
            .Because("the index leaves each report's text to report show");
    }

    [Test]
    public async Task Handoff_APackageNameAShellWouldRun_GetsNoCommand()
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "x; echo hi", ("1.0.0", "2.0.0"), new() { Severity = "Low" });

        var (_, text, _) = await InvokeAsync("handoff", "--path", _repoRoot);
        var (_, json, _) = await InvokeAsync("handoff", "--path", _repoRoot, "--json");

        await Assert.That(text).Contains("→ no command: the package name is not safe to paste into a shell\n");
        await Assert.That(text).DoesNotContain("report show npm:");
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("reports")[0].GetProperty("show").ValueKind)
            .IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task Handoff_JsonMode_ListsEachGuideOnceWithItsPackages()
    {
        MigrationGuide[] guides = [new(18, "https://example.test/v18.md"), new(null, "https://example.test/MIGRATION.md")];
        await ReportRows.SeedAsync(_repoRoot, "npm", "@angular/core", ("17.0.0", "18.0.0"), new() { MigrationGuides = guides });
        await ReportRows.SeedAsync(_repoRoot, "npm", "@angular/forms", ("17.0.0", "18.0.0"), new() { MigrationGuides = guides });

        var (_, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot, "--json");

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("migrationGuides").GetRawText()).IsEqualTo(
            """[{"major":18,"url":"https://example.test/v18.md","packages":["npm:@angular/core","npm:@angular/forms"]},"""
            + """{"major":null,"url":"https://example.test/MIGRATION.md","packages":["npm:@angular/core","npm:@angular/forms"]}]""");
    }

    [Test]
    public async Task Handoff_JsonModeEmptyScope_EmitsEmptyArray()
    {
        var (exit, stdout, _) = await InvokeAsync("handoff", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("reports").GetArrayLength()).IsEqualTo(0);
        await Assert.That(document.RootElement.GetProperty("migrationGuides").GetArrayLength()).IsEqualTo(0);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Handoff_JsonMode_DocumentIsWhatTheTextPrints(bool withReports)
    {
        if (withReports)
        {
            await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
            await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));
        }

        var (_, text, _) = await InvokeAsync("handoff", "-e", "npm", "--path", _repoRoot);
        var (_, json, _) = await InvokeAsync("handoff", "-e", "npm", "--path", _repoRoot, "--json");

        using var document = JsonDocument.Parse(json);
        var printed = document.RootElement.GetProperty("document").GetString()!.ReplaceLineEndings("\n");
        await Assert.That(WithoutPreparedDate(printed)).IsEqualTo(WithoutPreparedDate(text))
            .Because("the two runs may fall either side of midnight UTC");
    }

    private static string WithoutPreparedDate(string handoff) =>
        Regex.Replace(handoff, @" on \d{4}-\d{2}-\d{2} UTC", " on <date> UTC");

    private static async Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(params string[] args)
    {
        var (exit, stdout, stderr) = await OdyCli.InvokeAsync(args);
        return (exit, stdout.ReplaceLineEndings("\n"), stderr);
    }
}
