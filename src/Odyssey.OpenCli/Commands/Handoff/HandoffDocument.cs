using System.Globalization;
using System.Text;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>The Markdown <c>ody handoff</c> writes: a title, a short preamble, then one section per report.</summary>
internal static class HandoffDocument
{
    public const string NothingToHandOff = "Nothing to hand off.";

    public static string Render(IReadOnlyList<ChangeReportRecord> reports, DiscoveryFilter scope, DateTime preparedAt)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(scope);

        if (reports.Count == 0)
        {
            return NothingToHandOff + Environment.NewLine;
        }

        var sb = new StringBuilder();
        sb.Append("# Handoff: ").AppendLine(Title(reports));
        sb.AppendLine();
        sb.Append("Prepared by `ody handoff` on ")
          .Append(preparedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
          .Append(" UTC for ")
          .Append(Describe(scope))
          .AppendLine(". Each section below is one open change report. Apply them as the `ody-apply` skill describes: one dependency per branch and pull request. This document changes nothing; the next `ody discover && ody scan` replaces it.");

        foreach (var report in reports)
        {
            sb.AppendLine();
            sb.Append(report.ToMarkdown(headingLevel: 2));
        }

        return sb.ToString();
    }

    private static string Title(IReadOnlyList<ChangeReportRecord> reports)
    {
        var suppressed = reports.Count(r => r.IsSuppressed);
        var noun = reports.Count == 1 ? "report" : "reports";
        return suppressed == 0
            ? $"{reports.Count} open {noun}"
            : $"{reports.Count} open {noun} ({suppressed} suppressed)";
    }

    private static string Describe(DiscoveryFilter scope)
    {
        if (scope.IsUnrestricted)
        {
            return "every integration";
        }

        var parts = new List<string>(2);
        if (scope.Ecosystems.Count > 0)
        {
            parts.Add("ecosystem " + string.Join(", ", scope.Ecosystems.Select(e => e.EscapeMarkdownInline())));
        }
        if (scope.IdentifierPatterns.Count > 0)
        {
            parts.Add("identifier " + string.Join(" or ", scope.IdentifierPatterns.Select(p => p.EscapeMarkdownInline())));
        }
        return string.Join(", ", parts);
    }
}
