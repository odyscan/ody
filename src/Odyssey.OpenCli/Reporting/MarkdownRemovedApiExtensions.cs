using System.Text;
using Odyssey.Abstractions.Reporting;
using Odyssey.ConsoleUi.Output;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Draws the public API an upgrade removes, the same in the digest and the full report.</summary>
internal static class MarkdownRemovedApiExtensions
{
    /// <summary>A major can remove hundreds of types; <c>--json</c> has them all.</summary>
    internal const int MaxTypes = 20;

    internal const int MaxMembers = 10;

    extension(StringBuilder sb)
    {
        public void AppendRemovedApis(int level, IReadOnlyList<RemovedApi> removed)
        {
            if (removed.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            sb.Append(MarkdownReportFormatter.Heading(level)).AppendLine("Removed from the public API");
            foreach (var type in removed.Take(MaxTypes))
            {
                sb.Append("- ").Append(type.Type.ToMarkdownCodeSpan()).Append(type.IsWholeType ? $", the whole {(type.IsImportPath ? "import path" : "type")}" : $": {Members(type)}")
                  .Append(" (").Append(type.File.EscapeMarkdownInline()).AppendLine(")");
            }

            if (removed.Count > MaxTypes)
            {
                sb.Append("- and ").Append(Counted.Of(removed.Count - MaxTypes, removed.Any(type => type.IsImportPath) ? "more item" : "more type")).AppendLine(", all in --json");
            }
        }
    }

    private static string Members(RemovedApi type)
    {
        var shown = string.Join(", ", type.Members.Take(MaxMembers).Select(member => member.ToMarkdownCodeSpan()));
        return type.Members.Count > MaxMembers ? $"{shown} and {type.Members.Count - MaxMembers} more" : shown;
    }
}
