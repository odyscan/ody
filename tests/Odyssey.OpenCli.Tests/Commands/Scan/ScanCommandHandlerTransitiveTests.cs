using System.Text.Json;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerTransitiveTests : IDisposable
{
    private readonly ScanCommandHandlerFixture _fixture = new();
    private readonly SqliteLocalStore _localStore;

    public ScanCommandHandlerTransitiveTests()
    {
        _localStore = _fixture.LocalStore;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Run_AnEcosystemWithoutALockFile_SaysItsTransitivePackagesWereNotChecked()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0", feedUrl: "https://api.nuget.org/v3/index.json");

        var (_, text, _) = await InvokeAsync(OutputFormat.Text);
        var (_, json, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(text).Contains("no lock file for nuget")
            .Because("unavailable is never clean: "
                + "silence about a tree nobody could read must not pass for an all-clear");
        using var document = JsonDocument.Parse(json);
        var noLockFile = document.RootElement.GetProperty("transitive").GetProperty("noLockFile");
        await Assert.That(noLockFile.EnumerateArray().Select(e => e.GetString())).IsEquivalentTo(new string?[] { "nuget" });
    }

    [Test]
    public async Task Run_TransitivePackages_AreCheckedAndCountedApartFromIntegrations()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [
                new TransitivePackageRecord("npm", "minimist", "1.2.5", ["package-lock.json"], "https://registry.npmjs.org/"),
                new TransitivePackageRecord("npm", "@acme/internal", "2.0.0", ["package-lock.json"], "https://npm.acme.internal/"),
            ],
            ["npm"],
            UnreadSources.None,
            CancellationToken.None);

        var (exit, json, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(json);
        var transitive = document.RootElement.GetProperty("transitive");
        await Assert.That(transitive.GetProperty("checked").GetInt32()).IsEqualTo(1);
        await Assert.That(transitive.GetProperty("privateFeed").GetInt32()).IsEqualTo(1);
        await Assert.That(transitive.GetProperty("noLockFile").GetArrayLength()).IsEqualTo(0);
    }

    [Test]
    public async Task Run_TransitivePairATrackedIntegrationResolvesTo_IsLeftToTheIntegration()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0", feedUrl: "https://api.nuget.org/v3/index.json");
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("nuget", "polly", "8.4.0", ["packages.lock.json"], "https://api.nuget.org/v3/index.json")],
            ["nuget"],
            UnreadSources.None,
            CancellationToken.None);

        var (_, json, _) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(json);
        var transitive = document.RootElement.GetProperty("transitive");
        await Assert.That(transitive.GetProperty("checked").GetInt32()).IsEqualTo(0)
            .Because("removed from its manifest but still tracked, "
                + "the integration covers the version the lock resolves");
        await Assert.That(transitive.GetProperty("notVulnChecked").GetInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task Run_TransitiveNpmPackageNamedLikeATrackedOneInAnotherLetterCase_IsChecked()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("npm", "JSONStream", "1.0.3", feedUrl: "https://registry.npmjs.org/");
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("npm", "jsonstream", "1.0.3", ["package-lock.json"], "https://registry.npmjs.org/")],
            ["npm"],
            UnreadSources.None,
            CancellationToken.None);

        var (_, json, _) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("transitive").GetProperty("checked").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Run_TransitiveReportsCannotBeWritten_FailsTheRun()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await _fixture.ChangeReports.UpsertAsync(
            ChangeReportRecord.OnCurrentVersion(
                integrationId: null, "npm", "minimist", "1.2.5", new("vulnerable", Odyssey.Reporting.Models.Severity.High, ["package-lock.json"], [])),
            [],
            CancellationToken.None);
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_delete BEFORE DELETE ON change_reports BEGIN SELECT RAISE(ABORT, 'refused'); END;");

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError)
            .Because("the lock no longer resolves the pair, "
                + "so its report is retired, and the database refuses the delete");
        await Assert.That(stderr).Contains("failed to write transitive reports");
        await Assert.That(stderr).Contains("ody scan: done, 0 integrations, 0 reports, 1 failed")
            .Because("the failed write is what moves the exit code, so the totals count it");
    }

    [Test]
    public async Task Run_TransitiveReportsCannotBeWrittenUnderJson_PrintsOnlyTheResultDocument()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await _fixture.ChangeReports.UpsertAsync(
            ChangeReportRecord.OnCurrentVersion(
                integrationId: null, "npm", "minimist", "1.2.5", new("vulnerable", Odyssey.Reporting.Models.Severity.High, ["package-lock.json"], [])),
            [],
            CancellationToken.None);
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_delete BEFORE DELETE ON change_reports BEGIN SELECT RAISE(ABORT, 'refused'); END;");

        var (exit, stdout, stderr) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(stderr).Contains("ody scan: failed to write transitive reports");
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.TryGetProperty("error", out _)).IsFalse()
            .Because("scan already printed its result, so stdout keeps that one document");
    }

    private Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null) =>
        _fixture.InvokeAsync(format, noEnrichment, filter);

    private Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json") =>
        _fixture.SeedAsync(ecosystem, name, version, tracked, feedUrl);

    private Task ExecuteSqlAsync(string sql) => _fixture.ExecuteSqlAsync(sql);
}
