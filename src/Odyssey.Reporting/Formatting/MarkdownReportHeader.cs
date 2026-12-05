namespace Odyssey.Reporting.Formatting;

/// <summary>
/// The parts of a change report's title line: <c>{ecosystem} · {package} {from} → {to}</c>. Each field is
/// inline-escaped, and nothing parses the line back. The formatter adds the heading marker.
/// </summary>
public static class MarkdownReportHeader
{
    public const string EcosystemSeparator = " · ";

    public const string PackageVersionSeparator = " ";

    public const string VersionSeparator = " → ";
}
