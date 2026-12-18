using System.Text.RegularExpressions;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed partial class ScanColorTests
{
    private const string Remedy = "set GITHUB_TOKEN :rocket:";

    [Test]
    public async Task Summary_ColorOff_KeepsItsBytes()
    {
        const string Expected = """
            Scanned 2 integration(s) in /repo
            ┌───────────┬────────┬─────────┬────────┬──────────┬─────────┐
            │ Ecosystem │ Name   │ Current │ Status │ Versions │ Reports │
            ├───────────┼────────┼─────────┼────────┼──────────┼─────────┤
            │ npm       │ broken │ 1.0.0   │ failed │ 0        │ 0       │
            └───────────┴────────┴─────────┴────────┴──────────┴─────────┘
            1 up to date
            Total: 2 scanned, 0 with new versions, 0 report(s), 0 pruned, 1 failed
            ⚠ github-releases parked (rate-limited) in 1 integration(s)
                3 version(s) have no release notes
                fix: set GITHUB_TOKEN :rocket:
            """;

        await Assert.That(Render(color: false)).IsEqualTo(Expected.ReplaceLineEndings() + Environment.NewLine)
            .Because("tools read piped output, and Spectre markup would turn :rocket: into an emoji");
    }

    [Test]
    public async Task Summary_ColorOn_InksOnlyTheWordsThatCarryTheMeaning()
    {
        var colored = Render(color: true);

        await Assert.That(colored).Contains(Ink.Warning.Ansi("failed"));
        await Assert.That(colored).Contains($"1 {Ink.Good.Ansi("up to date")}");
        await Assert.That(colored).Contains(Ink.Warning.Ansi("⚠ github-releases parked"));
        await Assert.That(colored).Contains(Ink.Dim.Ansi($"    fix: {Remedy}"));
        await Assert.That(colored).Contains(Ink.Dim.Ansi("Total: 2 scanned, 0 with new versions, 0 report(s), 0 pruned, 1 failed"));
    }

    [Test]
    public async Task Summary_ColorOn_ReadsTheSameWithoutItsColor()
    {
        var plain = Render(color: false);
        var colored = Render(color: true);

        await Assert.That(plain).DoesNotContain("\u001b");
        await Assert.That(WithoutColor(colored)).IsEqualTo(plain);
    }

    /// <summary>Drops the ANSI codes and turns the rounded corners a terminal gets into the plain square ones.</summary>
    internal static string WithoutColor(string text) =>
        AnsiCode().Replace(text, string.Empty)
            .Replace('╭', '┌').Replace('╮', '┐').Replace('╰', '└').Replace('╯', '┘');

    [GeneratedRegex(@"\u001b\[[0-9;]*m")]
    private static partial Regex AnsiCode();

    private static string Render(bool color)
    {
        var stdout = new StringWriter();
        ScanIntegrationResult[] results =
        [
            Result("broken", ScanIntegrationStatus.Failed),
            Result("fine", ScanIntegrationStatus.Ok),
        ];
        ScanTextWriter.Write(
            OutputContext.Text(stdout) with { Color = color },
            new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None)
            {
                OpenReports = [],
                ParkedSources = [new ParkedSourceSummary("github-releases", EnrichmentEnding.RateLimited, 1, 3, Remedy)],
            });
        return stdout.ToString();
    }

    private static ScanIntegrationResult Result(string identifier, ScanIntegrationStatus status) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "npm",
                Identifier = identifier,
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 0,
            ReportsCreated: 0,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 0,
            Status: status,
            Error: status == ScanIntegrationStatus.Failed ? "registry blew up" : string.Empty);
}
