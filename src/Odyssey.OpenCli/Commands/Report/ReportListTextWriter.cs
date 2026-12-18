using System.Globalization;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>Renders the <c>ody report list</c> result as a table.</summary>
internal static class ReportListTextWriter
{
    public static void Write(
        OutputContext context,
        string repositoryPath,
        IReadOnlyList<ChangeReportRecord> reports)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        ArgumentNullException.ThrowIfNull(reports);

        var console = context.CreateConsole();

        console.Write("Reports in ");
        console.WriteLine(repositoryPath, context.StyleFor(Ink.Dim));

        if (reports.Count == 0)
        {
            console.WriteLine("No reports found. Run 'ody scan' to generate change reports.");
            context.Out.Flush();
            return;
        }

        var table = context.NewTable("Ecosystem", "Package", "From", "To", "Severity", "Status", "Generated");

        foreach (var report in reports)
        {
            var severity = report.Content.Report.Severity;
            var generated = report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            table.AddRow(
                context.Inked(report.Ecosystem),
                context.Inked(report.IsTransitive ? $"{report.Identifier} (transitive)" : report.Identifier),
                context.Inked(report.FromVersion),
                context.Inked(report.ToVersion),
                context.Inked(severity.ToString(), Ink.For(severity)),
                context.Inked(report.Status),
                context.Inked(generated, Ink.Dim));
        }

        console.Write(table);
        console.WriteLine($"Total: {reports.Count} report(s)", context.StyleFor(Ink.Dim));
        context.Out.Flush();
    }
}
