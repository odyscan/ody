using System.Text.Json;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

/// <summary>
/// Both scan writers list integrations by ecosystem, then identifier, in ordinal order. Each has an advisory, so the
/// text table lists them all at the same rank.
/// </summary>
public sealed class ScanWriterOrderTests
{
    /// <summary>
    /// Ordinal: npm before nuget, upper case before lower case. Out of order, and "alpha" before "Alpha", so a
    /// case-blind or ecosystem-only sort would keep a different order.
    /// </summary>
    private static readonly ScanIntegrationResult[] Unsorted =
    [
        Result(NuGetEcosystem.Key, "gamma"),
        Result(NpmEcosystem.Key, "zeta"),
        Result(NuGetEcosystem.Key, "alpha"),
        Result(NpmEcosystem.Key, "Beta"),
        Result(NuGetEcosystem.Key, "Alpha"),
    ];

    private static readonly string[] Expected =
    [
        $"{NpmEcosystem.Key}/Beta",
        $"{NpmEcosystem.Key}/zeta",
        $"{NuGetEcosystem.Key}/Alpha",
        $"{NuGetEcosystem.Key}/alpha",
        $"{NuGetEcosystem.Key}/gamma",
    ];

    [Test]
    public async Task JsonWriter_UnsortedResults_ListsThemByEcosystemThenIdentifier()
    {
        var sw = new StringWriter();

        ScanJsonWriter.Write(sw, Outcome(), pretty: false);

        using var document = JsonDocument.Parse(sw.ToString());
        var listed = document.RootElement.GetProperty("results").EnumerateArray()
            .Select(r => $"{r.GetProperty("ecosystem").GetString()}/{r.GetProperty("identifier").GetString()}");
        await Assert.That(string.Join(", ", listed)).IsEqualTo(string.Join(", ", Expected));
    }

    [Test]
    public async Task TextWriter_UnsortedResults_ListsThemByEcosystemThenIdentifier()
    {
        var sw = new StringWriter();

        ScanTextWriter.Write(OutputContext.Text(sw), Outcome());

        var rows = sw.ToString().Split('\n')
            .Select(RowKey)
            .Where(key => key is not null);
        await Assert.That(string.Join(", ", rows)).IsEqualTo(string.Join(", ", Expected));
    }

    /// <summary>"ecosystem/identifier" for a table row, or <c>null</c> for any other line.</summary>
    private static string? RowKey(string line)
    {
        var cells = line.Split('│', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return cells.Length > 2 && (cells[0] == NpmEcosystem.Key || cells[0] == NuGetEcosystem.Key)
            ? $"{cells[0]}/{cells[1]}"
            : null;
    }

    private static ScanOutcome Outcome() =>
        new("/repo", Unsorted, [], PrunedReports: 0, TransitiveScanSummary.None);

    private static ScanIntegrationResult Result(string ecosystem, string identifier) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = ecosystem,
                Identifier = identifier,
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 1,
            ReportsCreated: 0,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 1,
            Status: ScanIntegrationStatus.Ok,
            Error: string.Empty);
}
