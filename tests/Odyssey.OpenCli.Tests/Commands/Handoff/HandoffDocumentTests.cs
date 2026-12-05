using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Commands.Handoff;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Handoff;

/// <summary>Tests the document directly, where the date and scope can be pinned.</summary>
public sealed class HandoffDocumentTests
{
    private static readonly DateTime PreparedAt = new(2026, 9, 8, 14, 30, 0, DateTimeKind.Utc);

    [Test]
    public async Task Render_NoReports_SaysNothingToHandOff()
    {
        var document = HandoffDocument.Render([], DiscoveryFilter.None, PreparedAt);

        await Assert.That(document.Trim()).IsEqualTo(HandoffDocument.NothingToHandOff);
    }

    [Test]
    public async Task Render_PreambleNamesTheDateInUtcAndTheUnrestrictedScope()
    {
        var document = HandoffDocument.Render([Report("nuget", "Polly")], DiscoveryFilter.None, PreparedAt);

        await Assert.That(document).StartsWith("# Handoff: 1 open report");
        await Assert.That(document).Contains("Prepared by `ody handoff` on 2026-09-08 UTC for every integration.");
    }

    [Test]
    public async Task Render_NarrowedScope_NamesBothAxesEscaped()
    {
        var scope = new DiscoveryFilter(["npm"], "pol*");

        var document = HandoffDocument.Render([Report("npm", "polly")], scope, PreparedAt);

        await Assert.That(document).Contains(@"for ecosystem npm, identifier pol\*.");
    }

    [Test]
    public async Task Render_SeveralPatterns_NamesEveryPatternEscaped()
    {
        var scope = new DiscoveryFilter([], "pol*", "serilog");

        var document = HandoffDocument.Render([Report("nuget", "Polly")], scope, PreparedAt);

        await Assert.That(document).Contains(@"for identifier pol\* or serilog.");
    }

    [Test]
    public async Task Render_SuppressedReport_CountsInTheTitleAndKeepsTheFreezeNote()
    {
        var reports = new[] { Report("nuget", "Floating"), Report("nuget", "Exact", freezeNote: "frozen, no advisory") };

        var document = HandoffDocument.Render(reports, DiscoveryFilter.None, PreparedAt).ReplaceLineEndings("\n");

        await Assert.That(document).StartsWith("# Handoff: 2 open reports (1 suppressed)");
        await Assert.That(document).Contains("\n**Frozen:** frozen, no advisory\n");
    }

    [Test]
    public async Task Render_DemotesEveryReportToASectionOfTheDocument()
    {
        var document = HandoffDocument.Render([Report("nuget", "Polly")], DiscoveryFilter.None, PreparedAt)
            .ReplaceLineEndings("\n");

        await Assert.That(document).Contains("\n## nuget · Polly 1.0.0 → 2.0.0\n");
        await Assert.That(document.Split('\n').Count(line => line.StartsWith("# ", StringComparison.Ordinal))).IsEqualTo(1)
            .Because("only the document's own title is an H1; nothing a report renders may claim that level");
    }

    private static ChangeReportRecord Report(string ecosystem, string identifier, string freezeNote = "") => new()
    {
        IntegrationId = Guid.NewGuid(),
        Ecosystem = ecosystem,
        Identifier = identifier,
        FromVersion = "1.0.0",
        ToVersion = "2.0.0",
        IsSuppressed = freezeNote.Length > 0,
        FreezeNote = freezeNote,
        GeneratedAt = PreparedAt,
        Content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", Severity.Low, new ChangeReportMetadata([], [], [], [])),
            [],
            [],
            []),
    };
}
