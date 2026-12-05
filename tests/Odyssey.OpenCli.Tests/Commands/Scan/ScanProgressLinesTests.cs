using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanProgressLinesTests
{
    [Test]
    public async Task EveryLine_HasItsFixedShape()
    {
        var error = new StringWriter { NewLine = "\n" };

        ScanProgressLines.CheckingAdvisories(error);
        ScanProgressLines.Integration(error, 3, 40, Entry("nuget", "Serilog"));
        ScanProgressLines.CheckingTransitive(error);
        ScanProgressLines.Done(error, integrations: 40, reports: 12, failed: 1);

        await Assert.That(error.ToString()).IsEqualTo(
            "ody scan: checking advisories\n"
            + "ody scan: [3/40] nuget Serilog\n"
            + "ody scan: checking transitive packages\n"
            + "ody scan: done, 40 integrations, 12 reports, 1 failed\n");
    }

    [Test]
    public async Task Integration_WithControlCharactersInTheName_StripsThem()
    {
        var error = new StringWriter { NewLine = "\n" };

        ScanProgressLines.Integration(error, 1, 1, Entry("nu\u001bget", "evil\npkg\u001b[2J"));

        await Assert.That(error.ToString()).IsEqualTo("ody scan: [1/1] nuget evilpkg[2J\n")
            .Because("a name from the scanned repository must not break the line or move the cursor");
    }

    private static InventoryEntry Entry(string ecosystem, string identifier) =>
        new()
        {
            Ecosystem = ecosystem,
            Identifier = identifier,
            DiscoveredAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
}
