using System.Text.Json;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Tests.Commands.Report;

public sealed class ReportShowCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;

    public ReportShowCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-report-show");
        _repoRoot = _temp.Root;
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Show_HelpFlag_ExitsZeroWithFilterOptions()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--path");
        await Assert.That(stdout).Contains("--identifier");
        await Assert.That(stdout).Contains("--ecosystem");
    }

    [Test]
    public async Task Show_MissingIdentifier_ReturnsInvalidUsage()
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "show", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("ody report show npm:aws-sdk");
    }

    [Test]
    public async Task Show_EcosystemColonName_ShowsThatPackageOnly()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "npm:polly", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# npm · Polly 1.0.0 → 1.1.0");
        await Assert.That(stdout).DoesNotContain("nuget");
    }

    [Test]
    public async Task Show_EcosystemColonGlob_MatchesLikeIdentifier()
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "npm:pol*", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# npm · Polly");
    }

    [Test]
    public async Task Show_BareName_ShowsItInEveryEcosystem()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "Polly", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# npm · Polly");
        await Assert.That(stdout).Contains("# nuget · Polly");
    }

    [Test]
    [Arguments("-i", "Polly")]
    [Arguments("-e", "npm")]
    public async Task Show_PackageAndFilterOption_ReturnsInvalidUsage(string option, string value)
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "show", "npm:Polly", option, value, "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("not both");
    }

    [Test]
    [Arguments("npm:")]
    [Arguments(":Polly")]
    [Arguments(" ")]
    public async Task Show_BlankName_ReturnsInvalidUsage(string package)
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("report", "show", package, "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
    }

    [Test]
    public async Task Show_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-report-show-missing-" + Guid.NewGuid().ToString("N"));

        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "show", "-n", "Foo", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task Show_ByIdentifier_PrintsRenderedMarkdown()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new()
        {
            Severity = "Medium",
        });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-e", "nuget", "-n", "FluentValidation", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# nuget · FluentValidation 12.1.1 → 12.3.0");
        await Assert.That(stdout).Contains("**Severity:** Medium");
        await Assert.That(stdout).Contains("**Declared in:** src/App.csproj");
        await Assert.That(stdout).Contains("removed legacy API");
        await Assert.That(stdout.EndsWith('\n')).IsTrue();
        await Assert.That(stdout[^2]).IsNotEqualTo('\n');
    }

    [Test]
    public async Task Show_IdentifierIsCaseInsensitiveGlob()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-n", "fluent*", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("FluentValidation");
    }

    [Test]
    public async Task Show_RepeatedIdentifier_ShowsWhatEitherPatternMatches()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Dapper", ("2.0.0", "2.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-n", "fluent*", "-n", "polly", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# nuget · FluentValidation");
        await Assert.That(stdout).Contains("# nuget · Polly");
        await Assert.That(stdout).DoesNotContain("Dapper");
    }

    [Test]
    public async Task Show_NoWorkspaceYet_ReturnsNotFoundWithoutCreatingOne()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("report", "show", "-n", "Anything", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(Directory.Exists(_temp.Workspace.WorkspaceDirectory)).IsFalse();
    }

    [Test]
    public async Task Show_NoMatchingReport_ReturnsNotFound()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));

        var (exit, _, stderr) = await OdyCli.InvokeAsync("report", "show", "-n", "Missing", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(stderr.Length).IsGreaterThan(0);
    }

    [Test]
    public async Task Show_EcosystemNarrowsTheMatch()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-e", "npm", "-n", "Polly", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# npm · Polly");
        await Assert.That(stdout).DoesNotContain("# nuget · Polly");
    }

    [Test]
    public async Task Show_SeveralMatches_PrintsEachSeparatedByABlankLine()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "Polly", ("1.0.0", "1.1.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-n", "Polly", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("# npm · Polly");
        await Assert.That(stdout).Contains("\n\n# nuget · Polly");
    }

    [Test]
    public async Task Show_SuppressedReport_IsShownWhenNamed()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Frozen", ("2.0.0", "2.1.0"), new() { Suppressed = true });

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-n", "Frozen", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("**Frozen:**")
            .Because("the caller asked for this integration by name, so the held-back report is what they want to see");
    }

    [Test]
    public async Task Show_Default_PrintsTheDigest()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "show", "-n", "FluentValidation", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("- 12.3.0: removed legacy API");
    }

    [Test]
    public async Task Show_UpdateAcrossMajors_PutsTheirGuidesFirst()
    {
        const string guide17 = "https://github.com/owner/repo/blob/HEAD/docs/upgrading/version-17.md";
        const string untied = "https://github.com/owner/repo/blob/HEAD/UPGRADING.md";
        await ReportRows.SeedAsync(_repoRoot, "npm", "next", ("16.2.0", "17.0.0"), new()
        {
            MigrationGuides = [new MigrationGuide(17, guide17), new MigrationGuide(null, untied)],
        });

        var (_, text, _) = await OdyCli.InvokeAsync("report", "show", "npm:next", "--path", _repoRoot);
        var (_, json, _) = await OdyCli.InvokeAsync("report", "show", "npm:next", "--path", _repoRoot, "--json");

        await Assert.That(text).Contains($"Migration guides\n- 17: `{guide17}`\n- —: `{untied}`\n");
        await Assert.That(text.IndexOf("Migration guides", StringComparison.Ordinal))
            .IsLessThan(text.IndexOf("Breaking changes", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(json);
        var guides = document.RootElement.GetProperty("reports")[0].GetProperty("digest").GetProperty("migrationGuides");
        await Assert.That(guides.ToString()).IsEqualTo($$"""[{"major":17,"url":"{{guide17}}"},{"major":null,"url":"{{untied}}"}]""");
    }

    [Test]
    public async Task Show_Full_PrintsTheWholeReport()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync(
            "report", "show", "-n", "FluentValidation", "--full", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("- removed legacy API");
        await Assert.That(stdout).DoesNotContain("- 12.3.0: removed legacy API");
    }

    [Test]
    public async Task Show_JsonMode_EmitsTheDigest()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"));

        var (exit, stdout, _) = await OdyCli.InvokeAsync(
            "report", "show", "-n", "FluentValidation", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var report = document.RootElement.GetProperty("reports")[0];
        await Assert.That(report.TryGetProperty("markdown", out _)).IsFalse();
        var digest = report.GetProperty("digest");
        var breaking = digest.GetProperty("breakingChanges")[0];
        await Assert.That(breaking.GetProperty("version").GetString()).IsEqualTo("12.3.0");
        await Assert.That(breaking.GetProperty("text").GetString()).IsEqualTo("removed legacy API");
        string[] fields =
        [
            "advisories", "migrationGuides", "breakingChanges", "deprecations", "compatibilityNotes", "moreBreakingChanges",
            "moreDeprecations", "moreCompatibilityNotes", "newFeatures", "migrationSteps", "versions",
            "versionsWithNotes", "notesGaps",
        ];
        await Assert.That(digest.EnumerateObject().Select(p => p.Name)).IsEquivalentTo(fields)
            .Because("scripts read these names; docs/agents.md lists them");
    }

    [Test]
    public async Task Show_ReportWithACompareLink_ShowsItInTheHeaderAndTheJson()
    {
        const string url = "https://github.com/o/r/compare/12.1.1...12.3.0";
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new() { CompareUrl = url });

        var (_, text, _) = await OdyCli.InvokeAsync("report", "show", "-n", "FluentValidation", "--path", _repoRoot);
        var (_, json, _) = await OdyCli.InvokeAsync("report", "show", "-n", "FluentValidation", "--path", _repoRoot, "--json");

        await Assert.That(text[..text.IndexOf("Breaking changes", StringComparison.Ordinal)]).Contains($"Compare: `{url}`");
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("reports")[0].GetProperty("compareUrl").GetString()).IsEqualTo(url);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Show_JsonMode_StatesTheLicenseChangeOrNull(bool full)
    {
        await ReportRows.SeedAsync(_repoRoot, "npm", "changed", ("1.0.0", "2.0.0"), new() { LicenseChange = new LicenseChange("MIT", "Apache-2.0") });
        await ReportRows.SeedAsync(_repoRoot, "npm", "same", ("1.0.0", "2.0.0"));
        string[] mode = full ? ["--json", "--full"] : ["--json"];

        var (_, changed, _) = await OdyCli.InvokeAsync(["report", "show", "npm:changed", "--path", _repoRoot, .. mode]);
        var (_, same, _) = await OdyCli.InvokeAsync(["report", "show", "npm:same", "--path", _repoRoot, .. mode]);

        await Assert.That(RawField(changed, "licenseChange")).IsEqualTo("""{"from":"MIT","to":"Apache-2.0"}""");
        await Assert.That(RawField(same, "licenseChange")).IsEqualTo("null");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Show_JsonMode_StatesTheReleaseDateAndTheManifests(bool full)
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "Polly", ("8.4.0", "8.5.0"));
        await ReportRows.SeedAsync(_repoRoot, "npm", "undated", ("1.0.0", "2.0.0"), new() { ReleasedAt = DateTime.MinValue });
        string[] mode = full ? ["--json", "--full"] : ["--json"];

        var (_, dated, _) = await OdyCli.InvokeAsync(["report", "show", "nuget:Polly", "--path", _repoRoot, .. mode]);
        var (_, undated, _) = await OdyCli.InvokeAsync(["report", "show", "npm:undated", "--path", _repoRoot, .. mode]);

        await Assert.That(RawField(dated, "releasedAt")).IsEqualTo("\"2026-01-01T00:00:00.0000000Z\"");
        await Assert.That(RawField(undated, "releasedAt")).IsEqualTo("null");
        await Assert.That(RawField(dated, "manifestPaths")).IsEqualTo("""["src/App.csproj"]""");
    }

    private static string RawField(string json, string field)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("reports")[0].GetProperty(field).GetRawText();
    }

    [Test]
    public async Task Show_JsonModeFull_EmitsEnvelopeWithMarkdownAndRow()
    {
        await ReportRows.SeedAsync(_repoRoot, "nuget", "FluentValidation", ("12.1.1", "12.3.0"), new()
        {
            Severity = "Medium",
        });

        var (exit, stdout, _) = await OdyCli.InvokeAsync(
            "report", "show", "-n", "FluentValidation", "--full", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("report show");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(Path.GetFullPath(_repoRoot));
        var report = root.GetProperty("reports")[0];
        await Assert.That(report.GetProperty("ecosystem").GetString()).IsEqualTo("nuget");
        await Assert.That(report.GetProperty("package").GetString()).IsEqualTo("FluentValidation");
        await Assert.That(report.GetProperty("fromVersion").GetString()).IsEqualTo("12.1.1");
        await Assert.That(report.GetProperty("toVersion").GetString()).IsEqualTo("12.3.0");
        await Assert.That(report.GetProperty("severity").GetString()).IsEqualTo("Medium");
        await Assert.That(report.GetProperty("status").GetString()).IsEqualTo("active");
        await Assert.That(report.GetProperty("markdown").GetString()!).Contains("Breaking changes");
    }

    [Test]
    public async Task Show_JsonModeNoMatch_ReturnsNotFoundWithMessage()
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync(
            "report", "show", "-n", "Missing", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(stderr.Length).IsGreaterThan(0);
    }
}
