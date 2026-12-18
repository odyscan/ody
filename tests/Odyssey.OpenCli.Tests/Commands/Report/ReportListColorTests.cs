using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Commands.Scan;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Report;

public sealed class ReportListColorTests
{
    private static readonly ChangeReportRecord[] Reports =
        [Record("a", Severity.Critical), Record("b", Severity.High), Record("c", Severity.Medium), Record("d", Severity.Low)];

    [Test]
    public async Task List_ColorOn_InksEachSeverityWord()
    {
        var colored = Render(color: true);

        await Assert.That(colored).Contains(Ink.Critical.Ansi("Critical"));
        await Assert.That(colored).Contains(Ink.Warning.Ansi("High"));
        await Assert.That(colored).Contains(Ink.Dim.Ansi("Low"));
        await Assert.That(colored).Contains(" Medium ").Because("Medium prints in the terminal's normal color");
    }

    [Test]
    public async Task List_ColorOn_ReadsTheSameWithoutItsColor()
    {
        await Assert.That(ScanColorTests.WithoutColor(Render(color: true))).IsEqualTo(Render(color: false));
    }

    private static string Render(bool color)
    {
        var stdout = new StringWriter();
        ReportListTextWriter.Write(OutputContext.Text(stdout) with { Color = color }, "/repo", Reports);
        return stdout.ToString();
    }

    private static ChangeReportRecord Record(string identifier, Severity severity) =>
        new()
        {
            IntegrationId = Guid.NewGuid(),
            Ecosystem = "npm",
            Identifier = identifier,
            FromVersion = "1.0.0",
            ToVersion = "2.0.0",
            GeneratedAt = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc),
            Content = new ChangeReportContent(
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult("Summary.", severity, new ChangeReportMetadata([], [], [], [])),
                [],
                ["package.json"],
                []),
        };
}
