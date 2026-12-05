using System.Text.Json;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanSummaryCountsTests
{
    private static ScanIntegrationResult Result(
        string identifier, int written, int suppressed, int overrides, int notChecked, int vulnerable = 0) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "nuget",
                Identifier = identifier,
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 1,
            ReportsCreated: written,
            Suppressed: suppressed,
            Overrides: overrides,
            NotChecked: notChecked,
            Vulnerable: vulnerable,
            Status: ScanIntegrationStatus.Ok,
            Error: string.Empty);

    [Test]
    public async Task TextWriter_Summary_ReportsSecurityAdvisoryCount()
    {
        var results = new[]
        {
            Result("A", written: 1, suppressed: 0, overrides: 0, notChecked: 0, vulnerable: 1),
            Result("B", written: 1, suppressed: 0, overrides: 1, notChecked: 0, vulnerable: 1),
        };
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None));

        await Assert.That(sw.ToString()).Contains("Security: 2 package(s) with a security advisory (including 1 freeze override(s))")
            .Because("both a floating vulnerable package and a freeze override count, "
                + "and the overrides show as included");
    }

    [Test]
    public async Task TextWriter_SummaryFloatingVulnerableOnly_OmitsOverrideClarifier()
    {
        var results = new[]
        {
            Result("A", written: 1, suppressed: 0, overrides: 0, notChecked: 0, vulnerable: 1),
        };
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None));

        var text = sw.ToString();
        await Assert.That(text).Contains("Security: 1 package(s) with a security advisory");
        await Assert.That(text).DoesNotContain("freeze override");
    }

    [Test]
    public async Task TextWriter_Summary_ReportsSuppressedOverrideAndNotCheckedCounts()
    {
        var results = new[]
        {
            Result("A", written: 1, suppressed: 0, overrides: 0, notChecked: 0),
            Result("B", written: 1, suppressed: 0, overrides: 1, notChecked: 0),
            Result("C", written: 0, suppressed: 1, overrides: 0, notChecked: 1),
        };
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None));

        var text = sw.ToString();
        await Assert.That(text).Contains("1 suppressed (frozen)");
        await Assert.That(text).Contains("1 security override(s)");
        await Assert.That(text).Contains("not checked");
    }

    [Test]
    public async Task From_SuppressedFrozenIntegrationWithVersions_CountsTowardWithNewVersions()
    {
        var results = new[] { Result("A", written: 0, suppressed: 1, overrides: 0, notChecked: 0) };

        var counts = ScanSummaryCounts.From(results);

        await Assert.That(counts.WithNewVersions).IsEqualTo(1)
            .Because("a frozen, unaffected integration's report is suppressed, but it still found a new version");
        await Assert.That(counts.TotalReports).IsEqualTo(0);
    }

    [Test]
    public async Task From_CountsOnlyTheIntegrationsWhoseCredentialWasWithheld()
    {
        var results = new[]
        {
            Result("A", written: 1, suppressed: 0, overrides: 0, notChecked: 0) with { CredentialWithheld = true },
            Result("B", written: 1, suppressed: 0, overrides: 0, notChecked: 0),
            Result("C", written: 1, suppressed: 0, overrides: 0, notChecked: 0) with { CredentialWithheld = true },
        };

        var counts = ScanSummaryCounts.From(results);

        await Assert.That(counts.CredentialDenied).IsEqualTo(2)
            .Because("with one denied integration, counting the withheld ones and counting everything would agree");
        await Assert.That(counts.Scanned).IsEqualTo(3);
    }

    [Test]
    public async Task JsonWriter_Summary_IncludesFreezeCounts()
    {
        var results = new[]
        {
            Result("B", written: 1, suppressed: 0, overrides: 1, notChecked: 0),
            Result("C", written: 0, suppressed: 1, overrides: 0, notChecked: 1),
        };
        var sw = new StringWriter();

        ScanJsonWriter.Write(sw, new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None), pretty: false);

        using var doc = JsonDocument.Parse(sw.ToString());
        var summary = doc.RootElement.GetProperty("summary");
        await Assert.That(summary.GetProperty("suppressed").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("securityOverrides").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("notVulnChecked").GetInt32()).IsEqualTo(1);
    }
}
