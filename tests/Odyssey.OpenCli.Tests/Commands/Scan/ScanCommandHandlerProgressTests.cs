using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerProgressTests
{
    private static readonly TransitivePackageRecord Minimist =
        new("npm", "minimist", "1.2.5", ["package-lock.json"], "https://registry.npmjs.org/");

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Run_Offline_WritesOnlyEachIntegrationAndTheTotals(bool json)
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var failing = await fixture.SeedAsync("nuget", "BrokenPackage", "1.0.0");
        var ok = await fixture.SeedAsync("nuget", "WorkingPackage", "2.0.0");
        await SeedTransitiveAsync(fixture);
        fixture.Scanner.FailWith(failing.Id, new InvalidOperationException("registry blew up"));
        fixture.Scanner.WithVersions(
            ok.Id, ScanCommandHandlerFixture.NewDelta("2.1.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (_, _, stderr) = await fixture.InvokeAsync(json ? OutputFormat.Json : OutputFormat.Text, noEnrichment: true);

        var lines = Lines(stderr).Split('\n');
        await Assert.That(lines[..^1]).IsEquivalentTo(
            [
                "ody scan: [1/2] nuget BrokenPackage",
                "ody scan: nuget/BrokenPackage: registry blew up",
                "ody scan: [2/2] nuget WorkingPackage",
            ]);
        await Assert.That(lines[^1]).IsEqualTo("ody scan: done, 2 integrations, 1 reports, 1 failed");
    }

    [Test]
    public async Task Run_OnlineWithTransitivePackages_AlsoWritesALineAsEachPhaseStarts()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        await fixture.SeedAsync("npm", "left-pad", "1.3.0", feedUrl: "https://registry.npmjs.org/");
        await SeedTransitiveAsync(fixture);

        var (_, _, stderr) = await fixture.InvokeAsync(OutputFormat.Json);

        await Assert.That(Lines(stderr)).IsEqualTo(string.Join('\n',
            [
                "ody scan: finding changelog sources [1/1]",
                "ody scan: checking advisories",
                "ody scan: [1/1] npm left-pad",
                "ody scan: checking transitive packages",
                "ody scan: done, 1 integrations, 0 reports, 0 failed",
            ]));
    }

    [Test]
    public async Task Run_TransitivePackageWithAnAdvisory_CountsItsReportInTheTotals()
    {
        var found = AdvisoryLookup.Found([new SecurityAdvisory("GHSA-x", "9.8", null, "bad", "1.2.6", "u")]);
        using var fixture = new ScanCommandHandlerFixture(storedAdvisories: found);
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        await SeedTransitiveAsync(fixture);

        var (_, _, stderr) = await fixture.InvokeAsync(OutputFormat.Json);

        await Assert.That(Lines(stderr)).EndsWith("ody scan: done, 0 integrations, 1 reports, 0 failed");
    }

    [Test]
    public async Task Run_NoTrackedIntegrations_WritesOnlyTheTotals()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var (_, _, stderr) = await fixture.InvokeAsync(OutputFormat.Text, noEnrichment: true);

        await Assert.That(Lines(stderr)).IsEqualTo("ody scan: done, 0 integrations, 0 reports, 0 failed");
    }

    [Test]
    public async Task Run_CancelledWithSeveralPackagesRunning_StartsNoMoreAndWritesNoTotals()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        for (var package = 0; package < TrackedIntegrationScan.IntegrationsAtOnce * 2; package++)
        {
            await fixture.SeedAsync("nuget", $"Package{package}", "1.0.0");
        }

        using var cancellation = new CancellationTokenSource();
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        fixture.Scanner.OnScan = async _ =>
        {
            if (Interlocked.Increment(ref started) == 2)
            {
                await cancellation.CancelAsync();
                cancelled.TrySetResult();
            }

            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        };
        var stderr = new StringWriter();

        await Assert.That(() => fixture.Handler.RunAsync(
                true, DiscoveryFilter.None, OutputContext.Text(new StringWriter(), stderr), cancellation.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(fixture.Scanner.Calls.Count).IsLessThanOrEqualTo(TrackedIntegrationScan.IntegrationsAtOnce);
        await Assert.That(Lines(stderr.ToString())).DoesNotContain("done,");
    }

    [Test]
    public async Task Run_OnATerminal_ErasesTheStatusBeforeTheSummary()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        await fixture.SeedAsync("nuget", "WorkingPackage", "2.0.0");
        var terminal = new StringWriter { NewLine = "\n" };
        using var error = new StatusLineWriter(terminal, () => 80, Timeout.InfiniteTimeSpan);

        await fixture.Handler.RunAsync(
            true, DiscoveryFilter.None, OutputContext.Text(terminal, error), CancellationToken.None);

        var screen = terminal.ToString();
        await Assert.That(screen[..screen.IndexOf("Scanned", StringComparison.Ordinal)])
            .IsEqualTo("\r- ody scan: [1/1] nuget WorkingPackage\u001b[K\r\u001b[2K")
            .Because("stdout and stderr share the screen, so a status left up would run into the summary");
    }

    [Test]
    public async Task Run_OnATerminalWhenAPackageEnds_NamesTheOneStillRunning()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var slow = await fixture.SeedAsync("nuget", "A.Slow", "1.0.0");
        await fixture.SeedAsync("nuget", "B.Quick", "1.0.0");
        var terminal = new StringWriter { NewLine = "\n" };
        using var error = new StatusLineWriter(terminal, () => 80, Timeout.InfiniteTimeSpan);
        var quickStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = string.Empty;
        fixture.Scanner.OnScan = async request =>
        {
            if (request.IntegrationId != slow.Id)
            {
                quickStarted.TrySetResult();
                return;
            }

            await quickStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitUntilAsync(() =>
            {
                error.Tick();
                shown = terminal.ToString();
                return shown.EndsWith("ody scan: [2/2] nuget A.Slow\u001b[K", StringComparison.Ordinal);
            });
        };

        await fixture.Handler.RunAsync(
            true, DiscoveryFilter.None, OutputContext.Text(TextWriter.Null, error), CancellationToken.None);

        await Assert.That(shown).EndsWith("ody scan: [2/2] nuget A.Slow\u001b[K")
            .Because("the line would otherwise name a package that is done");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var tries = 0; tries < 200 && !condition(); tries++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }

    private static Task SeedTransitiveAsync(ScanCommandHandlerFixture fixture) =>
        fixture.TransitivePackages.ReplaceAsync(DiscoveryFilter.None, [Minimist], ["npm"], UnreadSources.None, CancellationToken.None);

    private static string Lines(string stderr) =>
        string.Join('\n', stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
