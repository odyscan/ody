using System.Text.Json;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanNotesGapWriterTests
{
    private const string NoSource = "no source configured";

    private static ScanIntegrationResult Result(string identifier, int withoutNotes, string reason = NoSource) =>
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
            VersionsFound: withoutNotes,
            ReportsCreated: 0,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 0,
            Status: ScanIntegrationStatus.Ok,
            Error: string.Empty)
        {
            VersionsWithoutNotes = new Dictionary<string, int> { [reason] = withoutNotes },
        };

    private static ScanOutcome Outcome(params ScanIntegrationResult[] results) =>
        new("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None);

    [Test]
    public async Task Write_ManyPackages_OneLinePerReasonNamingTheLargest()
    {
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), Outcome(
            Result("aws-sdk", 214), Result("lodash", 50), Result("react", 44), Result("left-pad", 1), Result("chalk", 2)));

        await Assert.That(sw.ToString()).Contains("311 version(s) without notes: no source configured");
        await Assert.That(sw.ToString()).Contains("    most in: aws-sdk 214, lodash 50, react 44, and 2 more");
    }

    [Test]
    public async Task Write_TwoReasons_LargestFirst()
    {
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), Outcome(
            Result("aws-sdk", 3, "github-releases: rate-limited"), Result("lodash", 9)));

        var lines = sw.ToString().Split('\n').Where(l => l.Contains("without notes")).ToList();
        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0]).Contains(NoSource);
    }

    [Test]
    public async Task Write_Json_CarriesTheSameCounts()
    {
        var sw = new StringWriter();

        ScanJsonWriter.Write(sw, Outcome(Result("aws-sdk", 214), Result("lodash", 50)), pretty: false);

        var gap = JsonDocument.Parse(sw.ToString()).RootElement.GetProperty("versionsWithoutNotes")[0];
        await Assert.That(gap.GetProperty("reason").GetString()).IsEqualTo(NoSource);
        await Assert.That(gap.GetProperty("versions").GetInt32()).IsEqualTo(264);
        await Assert.That(gap.GetProperty("largest")[0].GetProperty("identifier").GetString()).IsEqualTo("aws-sdk");
    }
}
