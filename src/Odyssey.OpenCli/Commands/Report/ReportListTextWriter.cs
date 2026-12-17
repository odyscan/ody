using System.Globalization;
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

        console.MarkupLine($"Reports in {context.Mark(Ink.Dim, repositoryPath)}");

        if (reports.Count == 0)
        {
            console.WriteLine("No reports found. Run 'ody scan' to generate change reports.");
            context.Out.Flush();
            return;
        }

        var table = context.NewTable("Ecosystem", "Package", "From", "To", "Severity", "Status", "Generated");

        foreach (var report in reports)
        {
            table.AddRow(
                Markup.Escape(report.Ecosystem),
                Markup.Escape(report.IsTransitive ? $"{report.Identifier} (transitive)" : report.Identifier),
                Markup.Escape(report.FromVersion),
                Markup.Escape(report.ToVersion),
                context.Mark(Ink.For(report.Content.Report.Severity), report.Severity),
                Markup.Escape(report.Status),
                context.Mark(Ink.Dim, report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
        }

        console.Write(table);
        console.MarkupLine(context.Mark(Ink.Dim, $"Total: {reports.Count} report(s)"));
        context.Out.Flush();
    }
}
