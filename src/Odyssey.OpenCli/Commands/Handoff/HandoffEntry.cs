using System.Text;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.ConsoleUi.Output;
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
    private readonly Func<string, string?> _command;

    /// <param name="report">The report the entry is about.</param>
    /// <param name="command">Turns an ody command into the line an agent runs, or null when the workspace's path is not safe to paste.</param>
    public HandoffEntry(ChangeReportRecord report, Func<string, string?> command)
    {
        ArgumentNullException.ThrowIfNull(report);
        Report = report;
        _digest = report.Digest();
        Unresolved = UnresolvedUpgrade.Of(report);
        _command = command;
    }

    public ChangeReportRecord Report { get; }

    /// <summary>What ody could not find for the upgrade, or null when nothing is missing.</summary>
    public UnresolvedUpgrade? Unresolved { get; }

    /// <summary>The command that shows the digest, or null when the package's name or the workspace's path is not safe to type.</summary>
    public string? ShowCommand => Report.TypedPackage is { } package ? _command($"report show {package}") : null;

    public int BreakingChanges => _digest.BreakingChanges.Count + _digest.MoreBreakingChanges;

    /// <summary>The versions that brought a breaking change, newest first.</summary>
    public IReadOnlyList<string> BreakingVersions => _digest.BreakingVersions;

    /// <summary>The types that lost public names.</summary>
    public int RemovedApis => Report.Content.Report.Metadata.RemovedApis.Length;

    public int Deprecations => _digest.Deprecations.Count + _digest.MoreDeprecations;

    public int CompatibilityNotes => _digest.CompatibilityNotes.Count + _digest.MoreCompatibilityNotes;

    /// <summary>
    /// An upgrade with no finding and no breaking change, which may shrink to a name in the index's last line.
    /// A report on the current version is a finding of its own, so it keeps its entry. So does an unsafe name,
    /// since the last line can't warn about it.
    /// </summary>
    public bool CanShrink =>
        BreakingChanges == 0
        && RemovedApis == 0
        && Report.TypedPackage is not null
        && !Report.CarriesAdvisory
        && !Report.CarriesStanding
        && !Report.CarriesDeprecation
        && !Report.IsCurrentVersionReport;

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
        sb.Append("→ ").AppendLine(ShowCommand?.ToMarkdownCodeSpan() ?? $"no command: {(Report.TypedPackage is null ? ChangeReportRecord.UnsafeToType : OutputContext.UnsafePath)}");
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
                RemovedFrom(),
                Counted.IfAny(Deprecations, "deprecation"),
                Counted.IfAny(CompatibilityNotes, "compatibility note"),
                Report.CarriesStanding ? $"registry: {Report.Content.Standing?.Word}" : null,
                Report.CarriesDeprecation ? "deprecated in the registry" : null,
                Report.IsTransitive ? "transitive" : null,
            }.OfType<string>(),
        ];
        var versions = Report.Content.IntermediateVersions.Count;
        var withoutNotes = Unresolved?.VersionsWithoutNotes.Count ?? 0;
        var nothingWasRead = withoutNotes > 0 && withoutNotes == versions;
        string[] known = reasons.Length == 0 && !nothingWasRead ? ["no known breaking change"] : reasons;
        return string.Join(", ", [.. known, .. WithoutNotes(withoutNotes, versions)]).EscapeMarkdownInline();
    }

    private static string[] WithoutNotes(int count, int versions) => (count, versions) switch
    {
        (0, _) => [],
        (_, 1) => ["no release notes"],
        _ => [$"no notes for {count} of {versions} versions"],
    };

    private string? RemovedFrom()
    {
        var paths = Report.Content.Report.Metadata.RemovedApis.Count(removed => removed.IsImportPath);
        string[] places = [.. new[] { Counted.IfAny(paths, "import path"), Counted.IfAny(RemovedApis - paths, "type") }.OfType<string>()];
        return places.Length == 0 ? null : $"API removed from {string.Join(" and ", places)}";
    }

    private string NewestBreakingVersions()
    {
        var versions = BreakingVersions;
        return string.Join(", ", versions.Take(VersionsShown)) + (versions.Count > VersionsShown ? ", …" : "");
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
