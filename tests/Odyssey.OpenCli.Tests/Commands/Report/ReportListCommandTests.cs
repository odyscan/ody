using System.Text.Json;
using Odyssey.Abstractions;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Commands.Report;

public sealed class ReportListCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;

    public ReportListCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-report-list");
        _repoRoot = _temp.Root;
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task List_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--path");
    }

    [Test]
    public async Task List_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-report-list-missing-" + Guid.NewGuid().ToString("N"));

        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "list", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task List_NoWorkspaceYet_ExitsZeroWithEmptyResult()
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr).Contains("ody report list: no ody workspace in");
        await Assert.That(Directory.Exists(_temp.Workspace.WorkspaceDirectory)).IsFalse()
            .Because("a read must not create the workspace");
    }

    [Test]
    [Arguments("--no-color")]
    [Arguments("--json")]
    public async Task List_DatabaseInAnotherFormat_SaysOnceOnStderrThatItWasEmptied(string flag)
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await _temp.LowerSchemaVersionAsync();

        var (exit, stdout, stderr) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, flag);
        var (_, _, secondStderr) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, flag);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr).Contains("ody report list: emptied the workspace database");
        await Assert.That(stderr).Contains("ody discover --path");
        await Assert.That(stderr).Contains("ody scan --path");
        await Assert.That(stdout).DoesNotContain("emptied");
        await Assert.That(secondStderr).DoesNotContain("emptied");
    }

    [Test]
    public async Task Discover_DatabaseInAnotherFormat_SuggestsOnlyTheScanThatFollows()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await _temp.LowerSchemaVersionAsync();

        var (_, _, stderr) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--no-color");

        await Assert.That(stderr).Contains("ody discover: emptied the workspace database");
        await Assert.That(stderr).Contains("ody scan --path");
        await Assert.That(stderr).DoesNotContain("ody discover --path");
    }

    [Test]
    public async Task List_NoWorkspaceYet_JsonShowsZeroReports()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("report list");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(Path.GetFullPath(_repoRoot));
        await Assert.That(root.GetProperty("reports").GetArrayLength()).IsEqualTo(0);
        await Assert.That(root.GetProperty("summary").GetProperty("total").GetInt32()).IsEqualTo(0);
        await Assert.That(root.TryGetProperty("document", out _)).IsFalse()
            .Because("only handoff prints a document");
    }

    [Test]
    public async Task List_WithReports_EmitsRowMetadata()
    {
        var generatedAt = new DateTime(2026, 3, 4, 10, 30, 0, DateTimeKind.Utc);
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new()
        {
            Severity = "Medium",
            GeneratedAt = generatedAt,
        });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var reports = document.RootElement.GetProperty("reports");
        await Assert.That(reports.GetArrayLength()).IsEqualTo(1);
        var report = reports[0];
        await Assert.That(report.GetProperty("ecosystem").GetString()).IsEqualTo("nuget");
        await Assert.That(report.GetProperty("package").GetString()).IsEqualTo("FluentValidation");
        await Assert.That(report.GetProperty("fromVersion").GetString()).IsEqualTo("12.1.1");
        await Assert.That(report.GetProperty("toVersion").GetString()).IsEqualTo("12.3.0");
        await Assert.That(report.GetProperty("severity").GetString()).IsEqualTo("Medium");
        await Assert.That(report.GetProperty("status").GetString()).IsEqualTo("active");
        await Assert.That(report.GetProperty("registryStanding").GetString()).IsEqualTo(string.Empty)
            .Because("an update report grades a version change and states nothing about the registry");
        await Assert.That(report.GetProperty("generatedAt").GetDateTime().ToUniversalTime()).IsEqualTo(generatedAt);
        await Assert.That(report.TryGetProperty("fileName", out _)).IsFalse();
    }

    [Test]
    public async Task List_OrdersBySeverityThenNewestFirst()
    {
        var january = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var february = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        await ReportRows.SeedAsync(_repoRoot, "nuget", "LowNewer", ("1.0.0", "1.0.1"), new() { GeneratedAt = february });
        await ReportRows.SeedAsync(_repoRoot, "nuget", "HighOlder", ("1.0.0", "2.0.0"), new() { Severity = "High", GeneratedAt = january });
        await ReportRows.SeedAsync(_repoRoot, "nuget", "HighNewer", ("1.0.0", "2.0.0"), new() { Severity = "High", GeneratedAt = february });
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Critical", ("1.0.0", "1.0.0"), new() { Severity = "Critical", GeneratedAt = january });

        var (_, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");

        using var document = JsonDocument.Parse(stdout);
        var packages = document.RootElement.GetProperty("reports").EnumerateArray()
            .Select(r => r.GetProperty("package").GetString() ?? string.Empty).ToList();
        await Assert.That(packages).IsEquivalentTo(["Critical", "HighNewer", "HighOlder", "LowNewer"], CollectionOrdering.Matching)
            .Because("what needs action first leads the list, whenever it was found");
    }

    [Test]
    public async Task List_TextMode_HasNoStatusColumn()
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "left-pad", ("1.0.0", "1.3.0"));

        var (_, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot);

        await Assert.That(stdout).DoesNotContain("Status").Because("without --all every row is active");
    }

    [Test]
    public async Task List_AllInTextMode_MarksTheSuppressedRows()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Active", ("1.0.0", "1.1.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Frozen", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (_, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--all");

        await Assert.That(stdout).Contains("Status");
        await Assert.That(stdout).Contains("suppressed");
    }

    [Test]
    public async Task List_TextMode_ShowsTableHeaders()
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "left-pad", ("1.0.0", "1.3.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("Ecosystem");
        await Assert.That(stdout).Contains("left-pad");
        await Assert.That(stdout).Contains("Total: 1 report(s)");
    }

    [Test]
    public async Task List_TextModeEmptyReports_PrintsHint()
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot);

        await Assert.That(stdout).Contains("No reports found");
    }

    [Test]
    public async Task List_ExcludesSuppressedReportsByDefault()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Active", ("1.0.0", "1.1.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Frozen", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var reports = document.RootElement.GetProperty("reports");
        await Assert.That(reports.GetArrayLength()).IsEqualTo(1);
        await Assert.That(reports[0].GetProperty("package").GetString()).IsEqualTo("Active");
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("suppressed").GetInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task List_ACurrentVersionReportGradedOnRegistryStanding_CarriesTheStandingInJson()
    {
        await ReportRows.SeedAsync(
            _repoRoot, "npm", "left-pad", ("1.3.0", "1.3.0"), new()
            {
                Severity = "Critical",
                Standing = RegistryStanding.Removed,
            });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var report = document.RootElement.GetProperty("reports")[0];
        await Assert.That(report.GetProperty("registryStanding").GetString()).IsEqualTo("removed");
    }

    [Test]
    public async Task List_ATransitiveReport_IsMarkedInTextAndJson()
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "minimist", ("1.2.5", "1.2.5"), new()
        {
            Severity = "Critical",
            Transitive = true,
        });
        await ReportRows.SeedAsync(_repoRoot, "npm", "react", ("18.2.0", "18.3.1"));

        var (_, json, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--json");
        var (_, text, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot);

        using var document = JsonDocument.Parse(json);
        var marks = document.RootElement.GetProperty("reports").EnumerateArray()
            .ToDictionary(r => r.GetProperty("package").GetString()!, r => r.GetProperty("transitive").GetBoolean());
        await Assert.That(marks["minimist"]).IsTrue();
        await Assert.That(marks["react"]).IsFalse();
        await Assert.That(text).Contains("(transitive)")
            .Because("the table may wrap the cell at the console width, so the marker is matched on its own");
    }

    [Test]
    public async Task List_All_IncludesSuppressedTaggedWithStatus()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Active", ("1.0.0", "1.1.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Frozen", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", _repoRoot, "--all", "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var reports = document.RootElement.GetProperty("reports");
        await Assert.That(reports.GetArrayLength()).IsEqualTo(2);

        var statuses = new Dictionary<string, string>();
        foreach (var entry in reports.EnumerateArray())
        {
            statuses[entry.GetProperty("package").GetString()!] = entry.GetProperty("status").GetString()!;
        }
        await Assert.That(statuses["Active"]).IsEqualTo("active");
        await Assert.That(statuses["Frozen"]).IsEqualTo("suppressed");
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("suppressed").GetInt32()).IsEqualTo(1);
    }
}
