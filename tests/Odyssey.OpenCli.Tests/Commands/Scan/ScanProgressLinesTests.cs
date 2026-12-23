using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanProgressLinesTests
{
    [Test]
    public async Task EveryLine_HasItsFixedShape()
    {
        var error = new StringWriter { NewLine = "\n" };

        ScanProgressLines.CheckingAdvisories(Piped(error));
        ScanProgressLines.Integration(Piped(error), 3, 40, Entry("nuget", "Serilog"));
        ScanProgressLines.CheckingTransitive(Piped(error));
        ScanProgressLines.Done(Piped(error), integrations: 40, reports: 12, failed: 1);

        await Assert.That(error.ToString()).IsEqualTo(
            "ody scan: checking advisories\n"
            + "ody scan: [3/40] nuget Serilog\n"
            + "ody scan: checking transitive packages\n"
            + "ody scan: done, 40 integrations, 12 reports, 1 failed\n");
    }

    [Test]
    public async Task EveryLine_InTheShell_NamesTheCommandWithoutOdy()
    {
        var error = new StringWriter { NewLine = "\n" };
        var shell = OutputContext.Json(TextWriter.Null, error) with { Interactive = true };

        ScanProgressLines.CheckingAdvisories(shell);
        ScanProgressLines.Done(shell, integrations: 40, reports: 12, failed: 1);

        await Assert.That(error.ToString()).IsEqualTo(
            "scan: checking advisories\n"
            + "scan: done, 40 integrations, 12 reports, 1 failed\n")
            .Because("a person reads the shell's stderr, even under --json");
    }

    [Test]
    public async Task Integration_WithControlCharactersInTheName_StripsThem()
    {
        var error = new StringWriter { NewLine = "\n" };

        ScanProgressLines.Integration(Piped(error), 1, 1, Entry("nu\u001bget", "evil\npkg\u001b[2J"));

        await Assert.That(error.ToString()).IsEqualTo("ody scan: [1/1] nuget evilpkg[2J\n")
            .Because("a name from the scanned repository must not break the line or move the cursor");
    }

    [Test]
    public async Task Progress_OnATerminal_RewritesOneLineAndKeepsTheEnd()
    {
        var terminal = new StringWriter { NewLine = "\n" };
        using var error = new StatusLineWriter(terminal, () => 80, Timeout.InfiniteTimeSpan);

        ScanProgressLines.FindingSources(Piped(error), 1, 2);
        ScanProgressLines.Integration(Piped(error), 3, 40, Entry("nuget", "Serilog"));
        error.Tick();
        ScanProgressLines.ClearStatus(Piped(error));
        ScanProgressLines.Done(Piped(error), integrations: 40, reports: 12, failed: 1);

        await Assert.That(terminal.ToString()).IsEqualTo(
            "\r- ody scan: finding changelog sources [1/2]\u001b[K"
            + "\r\\ ody scan: [3/40] nuget Serilog\u001b[K"
            + "\r\u001b[2K"
            + "ody scan: done, 40 integrations, 12 reports, 1 failed\n");
    }

    [Test]
    public async Task ClearStatus_OnAPipe_WritesNothing()
    {
        var error = new StringWriter();

        ScanProgressLines.ClearStatus(Piped(error));

        await Assert.That(error.ToString()).IsEmpty();
    }

    private static OutputContext Piped(TextWriter error) => OutputContext.Text(TextWriter.Null, error);

    private static InventoryEntry Entry(string ecosystem, string identifier) =>
        new()
        {
            Ecosystem = ecosystem,
            Identifier = identifier,
            DiscoveredAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
}
