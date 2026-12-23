using System.Globalization;
using System.Text.RegularExpressions;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>Renders the <c>ody report list</c> result as a table.</summary>
internal static partial class ReportListTextWriter
{
    private const string NoUpgrade = "—";

    public static void Write(
        OutputContext context,
        string repositoryPath,
        IReadOnlyList<ChangeReportRecord> reports,
        bool withStatus,
        DateTime now)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        ArgumentNullException.ThrowIfNull(reports);

        var console = context.CreateConsole();

        console.Write("Reports in ");
        console.WriteLine(repositoryPath, context.StyleFor(Ink.Dim));

        if (reports.Count == 0)
        {
            console.WriteLine($"No reports found. Run '{context.Invocation("scan")}' to generate change reports.");
            context.Out.Flush();
            return;
        }

        string[] status = withStatus ? ["Status"] : [];
        var table = context.NewTable(["Ecosystem", "Package", "From", "To", "Severity", .. status, "Generated"]);

        foreach (var report in reports)
        {
            table.AddRow(Cells(context, report, withStatus, now));
        }

        console.Write(table);
        console.WriteLine($"Total: {reports.Count} report(s)", context.StyleFor(Ink.Dim));
        var example = reports.Select(r => r.Package).FirstOrDefault(IsSafeToType) ?? "<ecosystem:name>";
        console.WriteLine($"Show one: {context.Invocation($"report show {example}")}", context.StyleFor(Ink.Dim));
        context.Out.Flush();
    }

    public static bool IsSafeToType(string package) => SafeToType().IsMatch(package);

    /// <summary>
    /// A package a shell reads as one plain word. The name comes from the scanned repository and the line is
    /// there to be copied, so any other name is never shown as a command.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z0-9@][A-Za-z0-9@._/:+-]*$")]
    private static partial Regex SafeToType();

    private static IEnumerable<Text> Cells(OutputContext context, ChangeReportRecord report, bool withStatus, DateTime now)
    {
        var severity = report.Content.Report.Severity;
        yield return context.Inked(report.Ecosystem);
        yield return context.Inked(report.IsTransitive ? $"{report.Identifier} (transitive)" : report.Identifier);
        yield return context.Inked(report.FromVersion);
        yield return context.Inked(report.IsCurrentVersionReport ? NoUpgrade : report.ToVersion);
        yield return context.Inked(severity.ToString(), Ink.For(severity));
        if (withStatus)
        {
            yield return context.Inked(report.Status, report.IsSuppressed ? Ink.Dim : null);
        }

        yield return context.Inked(Ago(now - report.GeneratedAt), Ink.Dim);
    }

    private static string Ago(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes}m ago"),
        { TotalDays: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours}h ago"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays}d ago"),
    };
}
