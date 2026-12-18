using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Output;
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

        await Assert.That(Lines(stderr)).IsEqualTo(string.Join('\n',
            [
                "ody scan: [1/2] nuget BrokenPackage",
                "ody scan: nuget/BrokenPackage: registry blew up",
                "ody scan: [2/2] nuget WorkingPackage",
                "ody scan: done, 2 integrations, 1 reports, 1 failed",
            ]));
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
    public async Task Run_Cancelled_WritesNoTotals()
    {
        using var fixture = new ScanCommandHandlerFixture();
        await fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var cancelled = await fixture.SeedAsync("nuget", "SlowPackage", "1.0.0");
        await fixture.SeedAsync("nuget", "UnreachedPackage", "1.0.0");
        fixture.Scanner.FailWith(cancelled.Id, new OperationCanceledException());
        var stderr = new StringWriter();

        await Assert.That(() => fixture.Handler.RunAsync(
                true, DiscoveryFilter.None, OutputContext.Text(new StringWriter(), stderr), CancellationToken.None))
            .Throws<OperationCanceledException>();

        await Assert.That(Lines(stderr.ToString())).IsEqualTo("ody scan: [1/2] nuget SlowPackage");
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

    private static Task SeedTransitiveAsync(ScanCommandHandlerFixture fixture) =>
        fixture.TransitivePackages.ReplaceAsync(DiscoveryFilter.None, [Minimist], ["npm"], [], CancellationToken.None);

    private static string Lines(string stderr) =>
        string.Join('\n', stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
