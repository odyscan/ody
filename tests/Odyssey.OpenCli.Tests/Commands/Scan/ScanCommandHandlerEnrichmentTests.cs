using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using ScannerSource = Odyssey.Abstractions.Scanner.DiscoveredEnrichmentSource;
using static Odyssey.OpenCli.Tests.Commands.Scan.ScanCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerEnrichmentTests : IDisposable
{
    private readonly ScanCommandHandlerFixture _fixture = new();
    private readonly SqliteLocalStore _localStore;
    private readonly FakeIntegrationScanner _scanner;
    private readonly FakeEnrichmentDiscoverer _enrichmentDiscoverer;
    private readonly FakeEnrichmentProber _enrichmentProber;

    public ScanCommandHandlerEnrichmentTests()
    {
        _localStore = _fixture.LocalStore;
        _scanner = _fixture.Scanner;
        _enrichmentDiscoverer = _fixture.EnrichmentDiscoverer;
        _enrichmentProber = _fixture.EnrichmentProber;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Run_MergesPersistedEnrichmentSourcesIntoScanRequest_AsTypedEnricherSources()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        await _localStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new ScannerSource(ScanSourceType.GitHubReleases,
                    "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false),
                new ScannerSource(ScanSourceType.Changelog,
                    "https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md", "CHANGELOG.md", "", true),
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        var sources = _scanner.Calls.Single().Sources;
        await Assert.That(sources).Count().IsEqualTo(3)
            .Because("the registry detector source joins the two merged enricher sources");
        await Assert.That(sources.Any(s => s.Type == ScanSourceType.NuGet
            && s.Url == "https://feed.test/v3/index.json")).IsTrue();
        await Assert.That(sources.Any(s => s.Type == ScanSourceType.GitHubReleases
            && s.Url == "https://api.github.com/repos/App-vNext/Polly/releases")).IsTrue();
        await Assert.That(sources.Any(s => s.Type == ScanSourceType.Changelog
            && s.Url == "https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md")).IsTrue();

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(0)
            .Because("the integration is stamped already, so the backfill pre-pass must not re-probe");
    }

    [Test]
    public async Task Run_UnstampedIntegration_BackfillResolvesPersistsAndMergesIntoSameScan()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false),
        ];

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(1);

        var refreshed = (await _localStore.ListIntegrationsAsync(CancellationToken.None)).Single(i => i.Identifier == "Polly");
        await Assert.That(refreshed.EnrichmentSourcesDiscoveredAt).IsNotNull();
        var persisted = await _localStore.ListEnrichmentSourcesAsync(entry.Id, CancellationToken.None);
        await Assert.That(persisted).Count().IsEqualTo(1);

        var sources = _scanner.Calls.Single().Sources;
        await Assert.That(sources.Any(s => s.Type == ScanSourceType.GitHubReleases
            && s.Url == "https://api.github.com/repos/App-vNext/Polly/releases")).IsTrue();
    }

    [Test]
    public async Task Run_NoEnrichment_SkipsBackfillButStillScans()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false),
        ];

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text, noEnrichment: true);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(0);
        var refreshed = (await _localStore.ListIntegrationsAsync(CancellationToken.None)).Single(i => i.Identifier == "Polly");
        await Assert.That(refreshed.EnrichmentSourcesDiscoveredAt).IsNull();
        await Assert.That(_scanner.Calls.Single().Sources[0].Url).IsEqualTo("https://feed.test/v3/index.json");
    }

    [Test]
    public async Task Run_NotesReadAfterAnOfflineScan_UpdatesTheReportAndSaysSo()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("npm", "ua-parser-js", "1.0.42");
        var release = NewDelta("2.0.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc));
        _scanner.WithVersions(entry.Id, release with { Enrichments = [] });
        await InvokeAsync(OutputFormat.Text, noEnrichment: true);

        _scanner.WithVersions(entry.Id, release with
        {
            Enrichments =
            [
                new VersionEnrichment(
                    ScanSourceType.GitHubReleases, "### Removed\n- The old parser", Kind: EnrichmentKind.PublishedRelease),
            ],
        });
        var (_, stdout, _) = await InvokeAsync(OutputFormat.Text);

        var report = (await _fixture.ReportsAsync()).Single().Content.Report;
        await Assert.That(report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(report.Metadata.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(stdout).Contains("Reports updated with new advisories, release notes, guides or API changes: 1");
    }

    [Test]
    public async Task Run_AlreadyStampedIntegration_BackfillDoesNotReprobe()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        await _localStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false)],
            DateTime.UtcNow,
            CancellationToken.None);

        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]);

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(0);
        var persisted = await _localStore.ListEnrichmentSourcesAsync(entry.Id, CancellationToken.None);
        await Assert.That(persisted).Count().IsEqualTo(1);
    }

    /// <summary>
    /// HttpClient reports its own timeout as a TaskCanceledException; with the budget still live that is one
    /// integration's failure, not the end of the pass.
    /// </summary>
    [Test]
    public async Task Run_BackfillDiscoveryTimesOut_MovesOnToTheNextIntegration()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");
        _enrichmentDiscoverer.FirstCallFailure =
            new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/owner/repo/releases", "GitHub Releases", "", false),
        ];

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(2);
        var integrations = await _localStore.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.Count(i => i.EnrichmentSourcesDiscoveredAt is not null)).IsEqualTo(1);
    }

    [Test]
    public async Task Run_BackfillResolveThrows_ScanStillSucceedsAndLeavesStampNull()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]);
        _enrichmentProber.Throw = new InvalidOperationException("network down");

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        var refreshed = (await _localStore.ListIntegrationsAsync(CancellationToken.None)).Single(i => i.Identifier == "Polly");
        await Assert.That(refreshed.EnrichmentSourcesDiscoveredAt).IsNull();
        var persisted = await _localStore.ListEnrichmentSourcesAsync(entry.Id, CancellationToken.None);
        await Assert.That(persisted).IsEmpty();
        await Assert.That(_scanner.Calls.Single().Sources).Count().IsEqualTo(1)
            .Because("the scan itself runs with just the registry source");
    }

    [Test]
    public async Task Run_UnstampedIntegrations_WritesALineAsEachSourceLookupEnds()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");

        var (_, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(stderr).Contains("ody scan: finding changelog sources [1/2]");
        await Assert.That(stderr).Contains("ody scan: finding changelog sources [2/2]");
    }

    [Test]
    public async Task Run_SourceLookupsFail_SaysOnceHowManyPackagesWait()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Throw = new HttpRequestException("network down");

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr)
            .Contains("ody scan: could not look up changelog sources for 2 packages; the next scan tries again");
    }

    [Test]
    public async Task Run_AHostRateLimitsTheLookups_NamesItOnceAndLeavesThePackagesForTheNextScan()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Throw = new TransientHttpRequestException(
            "1 of 3 enrichment source probes got no answer.", new HostRateLimitedException("raw.githubusercontent.com"));

        var (_, _, stderr) = await InvokeAsync(OutputFormat.Text);

        const string line = "ody scan: raw.githubusercontent.com rate-limited the changelog source lookups";
        await Assert.That(stderr.Split(line).Length - 1).IsEqualTo(1);
        await Assert.That(stderr).DoesNotContain("could not look up")
            .Because("held back by a rate limit is not a failed lookup");
        var integrations = await _localStore.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.All(i => i.EnrichmentSourcesDiscoveredAt is null)).IsTrue();
    }

    [Test]
    public async Task Run_TwoHostsRateLimitOneLookup_NamesBoth()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Throw = new TransientHttpRequestException(
            "2 of 3 enrichment source probes got no answer.",
            new AggregateException(
                new HostRateLimitedException("raw.githubusercontent.com"), new HostRateLimitedException("project.test")));

        var (_, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(stderr).Contains("ody scan: project.test rate-limited the changelog source lookups");
        await Assert.That(stderr).Contains("ody scan: raw.githubusercontent.com rate-limited the changelog source lookups");
    }

    [Test]
    public async Task Run_OneOfTwoLookupsFails_CountsOnePackageAndSavesTheOther()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");
        _enrichmentDiscoverer.FirstCallFailure = new HttpRequestException("network down");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/owner/repo/releases", "GitHub Releases", "", false),
        ];

        var (_, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(stderr)
            .Contains("ody scan: could not look up changelog sources for 1 package; the next scan tries again");
        var integrations = await _localStore.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.Count(i => i.EnrichmentSourcesDiscoveredAt is not null)).IsEqualTo(1);
    }

    [Test]
    public async Task Run_SavingFoundSourcesFails_IsNotCountedAsAFailedLookup()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await _fixture.ExecuteSqlAsync(
            "CREATE TRIGGER refuse_insert BEFORE INSERT ON enrichment_sources BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/owner/repo/releases", "GitHub Releases", "", false),
        ];

        var (exit, _, stderr) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr).DoesNotContain("could not look up")
            .Because("the lookup worked; the store refused the save, and the log says so");
    }

    [Test]
    public async Task Run_SeveralUnstampedIntegrations_LooksUpTheirSourcesAtOnce()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("nuget", "Serilog", "4.0.0");
        var started = 0;
        var bothStarted = new TaskCompletionSource();
        _enrichmentDiscoverer.OnCall = async () =>
        {
            if (Interlocked.Increment(ref started) >= 2)
                bothStarted.TrySetResult();
            await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        };
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/owner/repo", UrlKind.Repository)]);
        _enrichmentProber.Result =
        [
            new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/owner/repo/releases", "GitHub Releases", "", false),
        ];

        await InvokeAsync(OutputFormat.Text);

        var integrations = await _localStore.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.All(i => i.EnrichmentSourcesDiscoveredAt is not null)).IsTrue()
            .Because("each lookup waits for the other, so one at a time would time out the first");
    }

    [Test]
    public async Task Run_UnstampedIntegration_LooksUpAtItsStoredFeed()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.2.3", feedUrl: "https://nuget.acme.internal/v3/index.json");

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.LastPrimarySourceUrl).IsEqualTo("https://nuget.acme.internal/v3/index.json");
    }

    [Test]
    public async Task Run_NoSourcesFound_TheNextScanDoesNotLookAgain()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Polly", "8.4.0");

        await InvokeAsync(OutputFormat.Text);
        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(1);
    }

    [Test]
    [Arguments(6, 0)]
    [Arguments(8, 1)]
    public async Task Run_NothingFoundSomeDaysAgo_LooksAgainOnlyAfterAWeek(int daysAgo, int lookups)
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        await _localStore.SaveEnrichmentSourcesAsync(entry.Id, [], DateTime.UtcNow.AddDays(-daysAgo), CancellationToken.None);

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(lookups);
    }

    [Test]
    public async Task Run_SourcesFoundLongAgo_DoesNotLookAgain()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        await _localStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new ScannerSource(ScanSourceType.GitHubReleases,
                "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false)],
            DateTime.UtcNow.AddDays(-30),
            CancellationToken.None);

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(0);
    }

    [Test]
    [Arguments("someone/else", "jquery/jquery")]
    [Arguments(null, "jquery/jquery")]
    public async Task Run_ListedPackageWithOtherSavedSources_ReadsTheListedRepository(string? saved, string read)
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "jQuery", "3.4.1");
        _scanner.WithVersions(entry.Id, NewDelta("3.7.1", new DateTime(2023, 8, 28, 0, 0, 0, DateTimeKind.Utc)));
        await _localStore.SaveEnrichmentSourcesAsync(
            entry.Id, saved is null ? [] : [Releases(saved)], DateTime.UtcNow.AddDays(-1), CancellationToken.None);
        _enrichmentProber.Result = [Releases(read)];

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_scanner.Calls.Single().Sources.Where(s => s.Type == ScanSourceType.GitHubReleases).Select(s => s.Url))
            .IsEquivalentTo([Releases(read).Url]);
    }

    [Test]
    public async Task Run_ListedPackageReadFromItsRepository_IsNotLookedUpAgain()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "jQuery", "3.4.1");
        var stamp = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        await _localStore.SaveEnrichmentSourcesAsync(entry.Id, [Releases("jquery/jquery")], stamp, CancellationToken.None);

        await InvokeAsync(OutputFormat.Text);

        await Assert.That((await _localStore.FindIntegrationByIdAsync(entry.Id, CancellationToken.None))!.EnrichmentSourcesDiscoveredAt)
            .IsEqualTo(stamp);
    }

    private static ScannerSource Releases(string repository) =>
        new(ScanSourceType.GitHubReleases, $"https://api.github.com/repos/{repository}/releases", "GitHub Releases", "", false);

    [Test]
    public async Task Run_IntegrationWithNoFeedUrl_IsNotLookedUp()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0", feedUrl: string.Empty);
        _enrichmentDiscoverer.Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]);

        await InvokeAsync(OutputFormat.Text);

        await Assert.That(_enrichmentDiscoverer.Calls).IsEqualTo(0)
            .Because("a row with no resolved feed would be probed at a wrong default feed");
        var fetched = await _localStore.FindIntegrationByIdAsync(entry.Id, CancellationToken.None);
        await Assert.That(fetched!.EnrichmentSourcesDiscoveredAt).IsNull();
    }

    [Test]
    public async Task Run_PersistedUnknownEnrichmentType_IsSkippedFromTheMerge()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "Polly", "8.4.0");
        _scanner.WithVersions(entry.Id, NewDelta("8.5.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        await _localStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new ScannerSource(ScanSourceType.Blog, "https://example.com/feed", "Junk", "", false),
                new ScannerSource(ScanSourceType.Changelog,
                    "https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md", "CHANGELOG.md", "", true),
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        var sources = _scanner.Calls.Single().Sources;
        await Assert.That(sources).Count().IsEqualTo(2)
            .Because("the registry source joins the one recognised changelog source");
        await Assert.That(sources.Any(s => s.Url == "https://example.com/feed")).IsFalse();
        await Assert.That(sources.Any(s => s.Type == ScanSourceType.Changelog)).IsTrue();
    }

    private Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null) =>
        _fixture.InvokeAsync(format, noEnrichment, filter);

    private Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json") =>
        _fixture.SeedAsync(ecosystem, name, version, tracked, feedUrl);
}
