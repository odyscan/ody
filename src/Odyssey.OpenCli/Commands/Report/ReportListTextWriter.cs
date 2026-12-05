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

        console.WriteLine($"Reports in {repositoryPath}");

        if (reports.Count == 0)
        {
            console.WriteLine("No reports found. Run 'ody scan' to generate change reports.");
            context.Out.Flush();
            return;
        }

        var table = context.NewTable("Ecosystem", "Package", "From", "To", "Severity", "Status", "Generated");

        foreach (var report in reports)
        {
            table.AddEscapedRow(
                report.Ecosystem,
                report.IsTransitive ? $"{report.Identifier} (transitive)" : report.Identifier,
                report.FromVersion,
                report.ToVersion,
                report.Severity,
                report.Status,
                report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        }

        console.Write(table);
        console.WriteLine($"Total: {reports.Count} report(s)");
        context.Out.Flush();
    }
}
