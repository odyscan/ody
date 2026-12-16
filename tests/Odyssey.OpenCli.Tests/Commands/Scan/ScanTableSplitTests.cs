using Odyssey.Abstractions;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

/// <summary>The scan table lists what needs action and counts the rest.</summary>
public sealed class ScanTableSplitTests
{
    private const int MaxSummaryLines = 40;

    private static ScanIntegrationResult Result(string identifier, int vulnerable = 0, bool failed = false) =>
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
            VersionsFound: 1,
            ReportsCreated: 1,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: vulnerable,
            Status: failed ? ScanIntegrationStatus.Failed : ScanIntegrationStatus.Ok,
            Error: failed ? "boom" : string.Empty);

    private static ChangeReportRecord Report(
        ScanIntegrationResult result, Severity severity, string[]? breaking = null, string to = "2.0.0") =>
        new()
        {
            IntegrationId = result.Entry.Id,
            Ecosystem = result.Entry.Ecosystem,
            Identifier = result.Entry.Identifier,
            FromVersion = "1.0.0",
            ToVersion = to,
            GeneratedAt = DateTime.UtcNow,
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("summary", severity, new ChangeReportMetadata(breaking ?? [], [], [], [])),
                [],
                [],
                []),
        };

    private static string Write(IReadOnlyList<ScanIntegrationResult> results, IReadOnlyList<ChangeReportRecord> reports)
    {
        var sw = new StringWriter();
        ScanTextWriter.Write(
            OutputContext.Text(sw),
            new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None) { OpenReports = reports });
        return sw.ToString();
    }

    private static string[] Rows(string text) =>
        [.. text.Split('\n').Where(line => line.Contains("│ npm", StringComparison.Ordinal))];

    [Test]
    public async Task Write_ListsOnlyWhatNeedsAction()
    {
        var breaking = Result("breaking");
        var vulnerable = Result("vulnerable", vulnerable: 1);
        var failed = Result("failed", failed: true);
        var removed = Result("removed");
        var plain = Result("plain");
        var current = Result("current");
        var onCurrent = Report(removed, Severity.Low, to: "1.0.0");
        var removedReport = onCurrent with { Content = onCurrent.Content with { Standing = RegistryStanding.Removed } };

        var text = Write(
            [breaking, vulnerable, failed, removed, plain, current],
            [Report(breaking, Severity.Critical, ["Drop the old API"]), Report(vulnerable, Severity.High),
             removedReport, Report(plain, Severity.High)]);

        var rows = Rows(text);
        await Assert.That(rows.Length).IsEqualTo(4);
        await Assert.That(text).DoesNotContain("│ plain").And.DoesNotContain("│ current");
        await Assert.That(text).Contains("1 other upgrade with no known breaking change: ody report list");
        await Assert.That(text).Contains("1 up to date");
    }

    [Test]
    public async Task Write_OpenReportsUnknown_ListsEveryIntegration()
    {
        var sw = new StringWriter();

        ScanTextWriter.Write(
            OutputContext.Text(sw),
            new ScanOutcome("/repo", [Result("plain"), Result("current")], [], PrunedReports: 0, TransitiveScanSummary.None));

        await Assert.That(Rows(sw.ToString()).Length).IsEqualTo(2)
            .Because("without the reports the summary cannot tell what needs action, so it hides nothing");
        await Assert.That(sw.ToString()).DoesNotContain("up to date");
    }

    [Test]
    public async Task Write_OrdersRowsBySeverity()
    {
        var high = Result("aaa", vulnerable: 1);
        var critical = Result("zzz");

        var text = Write([high, critical], [Report(high, Severity.High), Report(critical, Severity.Critical, ["Gone"])]);

        var rows = Rows(text);
        await Assert.That(rows[0]).Contains("zzz");
        await Assert.That(rows[1]).Contains("aaa");
    }

    [Test]
    public async Task Write_ManyFindings_StaysUnderTheLimitAndCountsTheRest()
    {
        var results = Enumerable.Range(0, 200).Select(n => Result($"pkg{n:000}")).ToArray();
        var reports = results.Select(r => Report(r, Severity.Critical, ["Gone"])).ToArray();

        var text = Write(results, reports);

        await Assert.That(text.TrimEnd('\n').Split('\n').Length).IsLessThanOrEqualTo(MaxSummaryLines);
        await Assert.That(text).Contains($"and {200 - ScanTextWriter.MaxRows} more that need action: ody report list");
    }
}
