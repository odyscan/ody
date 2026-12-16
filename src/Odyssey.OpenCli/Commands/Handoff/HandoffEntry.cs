using System.Text;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>One report in the handoff index: what it is, why it matters in one line, and how to read its digest.</summary>
internal sealed class HandoffEntry
{
    /// <summary>The newest versions that brought a breaking change named in the text; the JSON names them all.</summary>
    private const int VersionsShown = 5;

    private readonly ReportDigest _digest;

    public HandoffEntry(ChangeReportRecord report)
    {
        ArgumentNullException.ThrowIfNull(report);
        Report = report;
        _digest = report.Digest();
    }

    public ChangeReportRecord Report { get; }

    /// <summary><c>ecosystem:name</c>, as <c>report show</c> takes it.</summary>
    public string Package => $"{Report.Ecosystem}:{Report.Identifier}";

    public string ShowCommand => $"ody report show {Package}";

    public int BreakingChanges => _digest.BreakingChanges.Count + _digest.MoreBreakingChanges;

    /// <summary>The versions that brought the breaking changes the digest shows, newest first.</summary>
    public IReadOnlyList<string> BreakingVersions =>
        [.. _digest.BreakingChanges.Select(e => e.Version).Distinct(StringComparer.Ordinal)];

    public int Deprecations => _digest.Deprecations.Count + _digest.MoreDeprecations;

    public int CompatibilityNotes => _digest.CompatibilityNotes.Count + _digest.MoreCompatibilityNotes;

    /// <summary>
    /// An upgrade with no advisory and no breaking change, which may shrink to a name in the index's last line.
    /// A report on the current version is a finding of its own, so it keeps its entry.
    /// </summary>
    public bool CanShrink => !Report.CarriesAdvisory && BreakingChanges == 0 && !Report.IsCurrentVersionReport;

    public static string Band(SecurityAdvisory advisory) => CvssSeverity.NormalizeBand(advisory.Severity);

    public string ToMarkdown()
    {
        var versions = Report.IsCurrentVersionReport ? Report.FromVersion : $"{Report.FromVersion} → {Report.ToVersion}";
        var sb = new StringBuilder();
        sb.Append("## ").Append(Report.Ecosystem.EscapeMarkdownInline()).Append(' ')
          .Append(Report.Identifier.EscapeMarkdownInline()).Append(' ').Append(versions.EscapeMarkdownInline())
          .Append(" · ").Append(Report.Severity);
        if (Report.IsSuppressed)
        {
            sb.Append(" (suppressed)");
        }

        sb.AppendLine();
        sb.AppendLine(Why());
        sb.Append("→ ").AppendLine(ShowCommand.ToMarkdownCodeSpan());
        return sb.ToString();
    }

    private string Why()
    {
        string[] reasons =
        [
            .. new[]
            {
                Advisories(),
                BreakingChanges == 0 ? null : $"{Counted.Of(BreakingChanges, "breaking change")} ({NewestBreakingVersions()})",
                Counted.IfAny(Deprecations, "deprecation"),
                Counted.IfAny(CompatibilityNotes, "compatibility note"),
                Report.CarriesStanding ? $"registry: {Report.Content.Standing?.Word}" : null,
                Report.CarriesDeprecation ? "deprecated in the registry" : null,
                Report.IsTransitive ? "transitive" : null,
            }.OfType<string>(),
        ];
        return reasons.Length == 0 ? "no known breaking change" : string.Join(", ", reasons).EscapeMarkdownInline();
    }

    private string NewestBreakingVersions()
    {
        var versions = BreakingVersions;
        var more = versions.Count > VersionsShown || _digest.MoreBreakingChanges > 0;
        return string.Join(", ", versions.Take(VersionsShown)) + (more ? ", …" : "");
    }

    private string? Advisories()
    {
        var advisories = Report.Content.SecurityAdvisories;
        if (advisories.Count == 0)
        {
            return null;
        }

        var noun = advisories.Count == 1 ? "advisory" : "advisories";
        return $"{noun} {string.Join(", ", advisories.Select(a => $"{a.Id} ({Band(a)})"))}";
    }
}
