using System.Globalization;
using Odyssey.Abstractions.Scanner;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Reporting;

internal static class MigrationGuideMarkdown
{
    extension(MigrationGuide guide)
    {
        /// <summary>The guide with the major it moves to, <c>—</c> for one that names none.</summary>
        public string ToMarkdown() =>
            $"{guide.Major?.ToString(CultureInfo.InvariantCulture) ?? "—"}: {guide.Url.ToMarkdownCodeSpan()}";
    }
}
