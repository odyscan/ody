using System.Text.Json;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Scan.ScanCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerRunTests : IDisposable
{
    private readonly ScanCommandHandlerFixture _fixture = new();
    private readonly OdysseyWorkspace _workspace;
    private readonly SqliteLocalStore _localStore;
    private readonly FakeIntegrationScanner _scanner;

    public ScanCommandHandlerRunTests()
    {
        _workspace = _fixture.Workspace;
        _localStore = _fixture.LocalStore;
        _scanner = _fixture.Scanner;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Run_StoreCannotBeOpened_ReturnsIoError()
    {
        Directory.CreateDirectory(_workspace.DatabasePath);

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.IoError);
        await Assert.That(stderr).StartsWith("ody scan: failed to set up local store: ");
    }

    [Test]
    public async Task Run_StoreCannotReadTheInventory_ReturnsIoError()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await ExecuteSqlAsync("ALTER TABLE integrations RENAME TO integrations_gone;");

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.IoError);
        await Assert.That(stderr).StartsWith("ody scan: failed to read inventory: ");
    }

    [Test]
    public async Task Run_EmptyInventory_ReturnsSuccessAndWritesNoReports()
    {
        await _localStore.InitializeAsync(CancellationToken.None);

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(await ReportsAsync()).IsEmpty();
    }

    [Test]
    public async Task Run_ManyPackages_ScansEightAtOnceAndListsThemInOrder()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        string[] names = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J"];
        foreach (var name in names)
        {
            await SeedAsync("nuget", name, "1.0.0");
        }

        var gathering = new Gathering(TrackedIntegrationScan.IntegrationsAtOnce + 1);
        _scanner.OnScan = _ => gathering.PassAsync();

        var (exit, stdout, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(gathering.MostAtOnce).IsEqualTo(TrackedIntegrationScan.IntegrationsAtOnce);
        var listed = JsonDocument.Parse(stdout).RootElement.GetProperty("results").EnumerateArray();
        await Assert.That(listed.Select(r => r.GetProperty("identifier").GetString()!))
            .IsEquivalentTo(names, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Run_NewVersionDelta_WritesReportRowAndPersistsTransition()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "FluentValidation", "12.1.1");
        _scanner.WithVersions(entry.Id, NewDelta("12.3.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        var report = (await ReportsAsync()).Single();
        await Assert.That((report.Identifier, report.FromVersion, report.ToVersion)).IsEqualTo(("FluentValidation", "12.1.1", "12.3.0"));

        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        await Assert.That(_scanner.Calls[0].Sources[0].Url).IsEqualTo("https://feed.test/v3/index.json");
        await Assert.That(_scanner.Calls[0].Sources[0].PackageId).IsEqualTo("FluentValidation");
    }

    [Test]
    public async Task Run_TwoConsecutiveRunsWithSameDelta_OnlyWritesReportOnce()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (first, _, _) = await InvokeAsync(OutputFormat.Text);
        var (second, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(first).IsEqualTo(ExitCodes.Success);
        await Assert.That(second).IsEqualTo(ExitCodes.Success);

        await Assert.That(await ReportsAsync()).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Run_ScannerThrowsForOneIntegration_ContinuesAndReturnsGeneralError()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var failing = await SeedAsync("nuget", "BrokenPackage", "1.0.0");
        var ok = await SeedAsync("nuget", "WorkingPackage", "2.0.0");

        _scanner.FailWith(failing.Id, new InvalidOperationException("registry blew up"));
        _scanner.WithVersions(ok.Id, NewDelta("2.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(stderr).Contains("BrokenPackage");
        await Assert.That(stderr).Contains("registry blew up");

        var report = (await ReportsAsync()).Single();
        await Assert.That((report.Identifier, report.FromVersion, report.ToVersion)).IsEqualTo(("WorkingPackage", "2.0.0", "2.1.0"));
    }

    [Test]
    public async Task Run_OneIntegrationFailsAsText_ListsTheFailureAndCountsTheRest()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var failing = await SeedAsync("nuget", "BrokenPackage", "1.0.0");
        await SeedAsync("nuget", "WorkingPackage", "2.0.0");
        _scanner.FailWith(failing.Id, new InvalidOperationException("registry blew up"));

        var (_, stdout, _) = await InvokeAsync(OutputFormat.Text);

        var statuses = stdout.Split('\n')
            .Select(line => line.Split('│', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(cells => cells is ["nuget", ..])
            .Select(cells => $"{cells[1]}={cells[3]}");
        await Assert.That(string.Join(", ", statuses)).IsEqualTo("BrokenPackage=failed");
        await Assert.That(stdout).Contains("1 up to date");
    }

    [Test]
    [Arguments("")]
    [Arguments("  ")]
    public async Task Run_ScannerThrowsWithABlankMessage_JsonStillCarriesAnError(string message)
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var failing = await SeedAsync("nuget", "BrokenPackage", "1.0.0");
        _scanner.FailWith(failing.Id, new InvalidOperationException(message));

        var (_, stdout, stderr) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var result = document.RootElement.GetProperty("results")[0];
        await Assert.That(result.GetProperty("status").GetString()).IsEqualTo("failed");
        await Assert.That(result.GetProperty("error").GetString()).IsEqualTo("InvalidOperationException with no message");
        await Assert.That(stderr).Contains("ody scan: nuget/BrokenPackage: InvalidOperationException with no message");
    }

    /// <summary>A cancellation is a shutdown, not one integration's failure, so it stops the whole run.</summary>
    [Test]
    public async Task Run_ScannerIsCancelled_Throws()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "SlowPackage", "1.0.0");
        _scanner.FailWith(entry.Id, new OperationCanceledException());

        await Assert.That(async () => await InvokeAsync(OutputFormat.Text)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Run_TheScanImprovesNotesAndParksASource_TheEnvelopeCountsThem()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "NotedPackage", "1.0.0");
        var released = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [
                new IntegrationVersion(Guid.NewGuid(), "1.1.0", released, "", null),
                new IntegrationVersion(Guid.NewGuid(), "1.2.0", released, "registry blurb", null)
                {
                    ReleaseNotesKind = EnrichmentKind.RegistryMetadata,
                },
            ],
            [],
            CancellationToken.None);
        var changelog = new VersionEnrichment(ScanSourceType.Changelog, "late notes", Kind: EnrichmentKind.ChangelogSection);
        _scanner
            .WithRecoveredEnrichments("1.1.0", changelog)
            .WithRecoveredEnrichments("1.2.0", changelog)
            .WithParked(new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.RateLimited, 3));

        var (_, stdout, _) = await InvokeAsync(OutputFormat.Json, noEnrichment: true);

        using var document = JsonDocument.Parse(stdout);
        var summary = document.RootElement.GetProperty("summary");
        await Assert.That(summary.GetProperty("notesRecovered").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("notesUpgraded").GetInt32()).IsEqualTo(1);
        var parked = document.RootElement.GetProperty("parkedSources").EnumerateArray().Single();
        await Assert.That(parked.GetProperty("integrations").GetInt32()).IsEqualTo(1);
        await Assert.That(parked.GetProperty("versionsWithoutNotes").GetInt32()).IsEqualTo(3);
    }

    [Test]
    public async Task Run_Online_TheAdvisoryPassQueriesTrackedAndTransitivePackages()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0", feedUrl: "https://api.nuget.org/v3/index.json");
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("npm", "minimist", "1.2.5", ["package-lock.json"], "https://registry.npmjs.org/")],
            ["npm"],
            UnreadSources.None,
            CancellationToken.None);

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_fixture.Osv.LastQueries!.Select(q => q.Identifier)).IsEquivalentTo(["Polly", "minimist"]);
    }

    [Test]
    public async Task Run_JsonOutput_EmitsExpectedEnvelopeShape()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "FluentValidation", "12.1.1");
        _scanner.WithVersions(entry.Id, NewDelta("12.3.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, stdout, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("scan");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(_workspace.RepositoryRoot);

        var results = root.GetProperty("results");
        await Assert.That(results.GetArrayLength()).IsEqualTo(1);
        await Assert.That(results[0].GetProperty("identifier").GetString()).IsEqualTo("FluentValidation");
        await Assert.That(results[0].GetProperty("status").GetString()).IsEqualTo("ok");
        await Assert.That(results[0].GetProperty("reportsCreated").GetInt32()).IsEqualTo(1);

        var summary = root.GetProperty("summary");
        await Assert.That(summary.GetProperty("scanned").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("withNewVersions").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("failed").GetInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task Run_UntrackedIntegration_IsNotScanned()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var tracked = await SeedAsync("nuget", "Tracked", "1.0.0");
        var untracked = await SeedAsync("nuget", "Untracked", "1.0.0", tracked: false);
        _scanner.WithVersions(tracked.Id, NewDelta("1.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        _scanner.WithVersions(untracked.Id, NewDelta("1.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        await Assert.That(_scanner.Calls[0].Sources[0].PackageId).IsEqualTo("Tracked");
        var reports = (await ReportsAsync()).Select(r => r.Identifier).ToHashSet();
        await Assert.That(reports).IsEquivalentTo(["Tracked"]);
    }

    [Test]
    public async Task Run_ScopedByIdentifier_OnlyScansMatchingIntegrations()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var polly = await SeedAsync("nuget", "Polly", "8.4.0");
        var fluent = await SeedAsync("nuget", "FluentValidation", "12.1.1");
        _scanner.WithVersions(polly.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        _scanner.WithVersions(fluent.Id, NewDelta("12.3.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(
            OutputFormat.Text, filter: new DiscoveryFilter([], "Polly"));

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        await Assert.That(_scanner.Calls[0].Sources[0].PackageId).IsEqualTo("Polly");
        var reports = (await ReportsAsync()).Select(r => r.Identifier).ToHashSet();
        await Assert.That(reports).IsEquivalentTo(["Polly"]);
    }

    [Test]
    public async Task Run_ScopedByEcosystem_OnlyScansMatchingEcosystem()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var nugetEntry = await SeedAsync("nuget", "Polly", "8.4.0");
        var npmEntry = await SeedAsync("npm", "left-pad", "1.0.0");
        _scanner.WithVersions(nugetEntry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        _scanner.WithVersions(npmEntry.Id, NewDelta("1.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(
            OutputFormat.Text, filter: new DiscoveryFilter(["npm"], null));

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        await Assert.That(_scanner.Calls[0].Sources[0].PackageId).IsEqualTo("left-pad");
    }

    [Test]
    public async Task Run_ScopedByEcosystemAndIdentifier_AppliesBothAxesAsAnd()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var npmPolly = await SeedAsync("npm", "Polly", "1.0.0");
        var nugetPolly = await SeedAsync("nuget", "Polly", "8.4.0");
        var nugetFluent = await SeedAsync("nuget", "FluentValidation", "12.1.1");
        _scanner.WithVersions(npmPolly.Id, NewDelta("1.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        _scanner.WithVersions(nugetPolly.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        _scanner.WithVersions(nugetFluent.Id, NewDelta("12.3.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(
            OutputFormat.Text, filter: new DiscoveryFilter(["nuget"], "Polly"));

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        var reports = (await ReportsAsync()).Select(r => (r.Ecosystem, r.Identifier)).ToHashSet();
        await Assert.That(reports).IsEquivalentTo([("nuget", "Polly")]);
    }

    [Test]
    public async Task Run_UnknownEcosystem_ReturnsInvalidUsageAndScansNothing()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");

        var (exit, _, stderr) = await InvokeAsync(
            OutputFormat.Text, filter: new DiscoveryFilter(["nuegt"], null));

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("nuegt");
        await Assert.That(_scanner.Calls).Count().IsEqualTo(0);
    }

    private Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null) =>
        _fixture.InvokeAsync(format, noEnrichment, filter);

    private Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json") =>
        _fixture.SeedAsync(ecosystem, name, version, tracked, feedUrl);

    private Task ExecuteSqlAsync(string sql) => _fixture.ExecuteSqlAsync(sql);

    private Task<IReadOnlyList<ChangeReportRecord>> ReportsAsync() => _fixture.ReportsAsync();
}
