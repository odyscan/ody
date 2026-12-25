using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.ConsoleUi.Output;
using Odyssey.NuGet;
using Odyssey.OpenCli.Commands.Trust;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Renders the <c>ody scan</c> result as a table and summary lines. Every line is written as plain text, never as
/// Spectre markup, which would turn <c>:name:</c> into an emoji.
/// </summary>
internal static class ScanTextWriter
{
    private const int MaxListedIdentifiers = 3;

    public const int MaxRows = ScanTable.MaxRows;

    private static void WriteTable(OutputContext context, IAnsiConsole console, ScanOutcome outcome)
    {
        var table = ScanTable.From(outcome);
        WriteRows(context, console, table.Rows);
        if (table.MoreRows > 0)
        {
            var failed = table.MoreFailed > 0 ? $"; {Counted.Of(table.MoreFailed, "failed scan")}: {context.Suggestion("scan --json")}" : string.Empty;
            context.WriteCommandLine($"and {table.MoreRows} more that need action: {context.Suggestion("report list")}{failed}");
        }

        if (Counted.IfAny(table.Upgrades, "other upgrade") is { } upgrades)
        {
            context.WriteCommandLine($"{upgrades} with no known breaking change: {context.Suggestion("report list")}", Ink.Dim);
        }

        if (table.Frozen > 0)
        {
            context.WriteCommandLine($"{table.Frozen} frozen with an upgrade held back: {context.Suggestion("report list --all")}", Ink.Dim);
        }

        if (table.Notices > 0)
        {
            context.WriteCommandLine($"{table.Notices} with a notice on its current version: {context.Suggestion("report list")}", Ink.Dim);
        }

        if (table.UpToDate > 0)
        {
            console.Write($"{table.UpToDate} ");
            Line(console, "up to date", context.StyleFor(Ink.Good));
        }
    }

    private static void WriteRows(OutputContext context, IAnsiConsole console, IReadOnlyList<ScanIntegrationResult> results)
    {
        if (results.Count == 0)
        {
            return;
        }

        var table = context.NewTable("Ecosystem", "Name", "Current", "Status", "Versions", "Reports");
        foreach (var result in results)
        {
            var version = string.IsNullOrEmpty(result.Entry.ResolvedVersion) ? "-" : result.Entry.ResolvedVersion;
            table.AddRow(
                context.Inked(result.Entry.Ecosystem),
                context.Inked(result.Entry.Identifier),
                context.Inked(version),
                context.Inked(result.StatusWord, result.IsFailed ? Ink.Warning : null),
                context.Inked(result.VersionsFound.ToString()),
                context.Inked(result.ReportsCreated.ToString()));
        }

        console.Write(table);
    }

    public static void Write(OutputContext context, ScanOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome.RepositoryPath);
        ArgumentNullException.ThrowIfNull(outcome.Results);
        ArgumentNullException.ThrowIfNull(outcome.CredentialDenials);
        ArgumentNullException.ThrowIfNull(outcome.Transitive);

        var console = context.CreateConsole();

        Note(context, console, $"Scanned {outcome.Results.Count} integration(s) in {outcome.RepositoryPath}");

        if (outcome.Results.Count == 0)
        {
            context.WriteCommandLine($"No integrations found. Run {context.QuotedSuggestion("discover")} first.");
            WriteTransitive(context, console, outcome.Transitive);
            context.Out.Flush();
            return;
        }

        WriteTable(context, console, outcome);

        var counts = ScanSummaryCounts.From(outcome.Results);
        Note(
            context,
            console,
            $"Total: {counts.Scanned} scanned, {counts.WithNewVersions} with new versions, {counts.TotalReports} report(s), "
            + $"{outcome.PrunedReports} pruned, {counts.Failed} failed");

        if (counts.Suppressed > 0 || counts.Overrides > 0)
        {
            Note(context, console, $"Frozen: {counts.Suppressed} suppressed (frozen), {counts.Overrides} security override(s)");
        }

        if (counts.Vulnerable > 0)
        {
            var overridesNote = counts.Overrides > 0
                ? $" (including {counts.Overrides} freeze override(s))"
                : string.Empty;
            Line(console, $"Security: {counts.Vulnerable} package(s) with a security advisory{overridesNote}");
        }

        if (counts.NotChecked > 0)
        {
            Warn(context, console, "⚠ advisory check unavailable", $" — {counts.NotChecked} integration(s) not checked");
        }

        WriteTransitive(context, console, outcome.Transitive);
        WriteCredentialDenials(context, console, outcome.CredentialDenials, counts.CredentialDenied);
        WriteParkedSources(context, console, outcome.ParkedSources);
        WriteNotesGaps(console, outcome.NotesGaps);

        var notesRecovered = outcome.Results.Sum(r => r.NotesRecovered);
        if (notesRecovered > 0)
        {
            Note(context, console, $"Release notes found for {notesRecovered} stored version(s) that had none");
        }

        var notesUpgraded = outcome.Results.Sum(r => r.NotesUpgraded);
        if (notesUpgraded > 0)
        {
            Note(context, console, $"Release notes improved for {notesUpgraded} stored version(s)");
        }

        var reportsUpdated = outcome.Results.Sum(r => r.ReportsUpdated);
        if (reportsUpdated > 0)
        {
            Line(console, $"Reports updated with newly read release notes, guides or API changes: {reportsUpdated}");
        }

        context.Out.Flush();
    }

    private static void WriteParkedSources(OutputContext context, IAnsiConsole console, IReadOnlyList<ParkedSourceSummary> parked)
    {
        foreach (var source in parked)
        {
            Warn(
                context,
                console,
                $"⚠ {source.SourceType} parked",
                $" ({source.Reason.ReportText}) in {source.Integrations} integration(s)");
            Line(console, $"    {source.VersionsWithoutNotes} version(s) have no release notes");
            if (source.Remedy.Length > 0)
            {
                Fix(context, console, source.Remedy);
            }
        }
    }

    private static void WriteNotesGaps(IAnsiConsole console, IReadOnlyList<NotesGap> gaps)
    {
        foreach (var gap in gaps)
        {
            string[] named =
            [
                .. gap.Largest.Select(p => $"{p.Identifier} {p.Versions}"),
                .. gap.OtherPackages > 0 ? [$"and {gap.OtherPackages} more"] : Array.Empty<string>(),
            ];
            Line(console, $"{gap.Versions} version(s) without notes: {gap.Reason}");
            Line(console, $"    most in: {string.Join(", ", named)}");
        }
    }

    private static void WriteTransitive(OutputContext context, IAnsiConsole console, TransitiveScanSummary transitive)
    {
        var result = transitive.Result;
        if (result.Checked > 0)
        {
            Note(context, console, $"Transitive: {result.Checked} checked, {result.Vulnerable} with a security advisory");
        }

        if (result.PrivateFeed > 0)
        {
            Warn(context, console, $"⚠ {result.PrivateFeed} transitive package(s) on a private feed", " not checked for advisories");
        }

        var unavailable = result.NotChecked - result.PrivateFeed;
        if (unavailable > 0)
        {
            Warn(context, console, "⚠ advisory check unavailable", $" — {unavailable} transitive package(s) not checked");
        }

        if (transitive.NoLockFile.Count > 0)
        {
            console.Write($"⚠ no lock file for {string.Join(", ", transitive.NoLockFile)}", context.StyleFor(Ink.Warning));
            console.Write(": transitive packages not checked for advisories");
            if (transitive.NoLockFile.Contains(NuGetEcosystem.Key, StringComparer.OrdinalIgnoreCase))
            {
                console.Write(" (for NuGet, set RestorePackagesWithLockFile to write packages.lock.json)", context.StyleFor(Ink.Dim));
            }

            console.WriteLine();
        }
    }

    private static void WriteCredentialDenials(
        OutputContext context, IAnsiConsole console, IReadOnlyList<CredentialDenialReport> denials, int affectedIntegrations)
    {
        if (denials.Count == 0)
        {
            return;
        }

        Warn(context, console, "⚠ credential not sent", $" — {affectedIntegrations} integration(s) scanned without it");

        foreach (var report in denials)
        {
            Line(console, $"  {report.Denial.Host} — {report.Denial.Reason.Description}");
            Line(console, $"    declared in: {report.Denial.DeclaringConfigPath}");

            if (report.Identifiers.Count > 0)
            {
                Line(console, $"    affected: {FormatAffected(report.Identifiers)}");
            }

            Fix(context, console, report.RemedyWith(context.Invocation(TrustCommand.AddLabel)));
        }
    }

    /// <summary>A warning: its <paramref name="head"/> in the warning ink, the <paramref name="rest"/> plain.</summary>
    private static void Warn(OutputContext context, IAnsiConsole console, string head, string rest)
    {
        console.Write(head.WithoutControlCharacters(), context.StyleFor(Ink.Warning));
        Line(console, rest);
    }

    private static void Fix(OutputContext context, IAnsiConsole console, string remedy) =>
        Note(context, console, $"    fix: {remedy}");

    /// <summary>A count, path or hint, dimmed so the lines that need action stand out.</summary>
    private static void Note(OutputContext context, IAnsiConsole console, string line) =>
        Line(console, line, context.StyleFor(Ink.Dim));

    private static void Line(IAnsiConsole console, string line, Style? style = null) =>
        console.WriteLine(line.WithoutControlCharacters(), style ?? Style.Plain);

    private static string FormatAffected(IReadOnlyList<string> identifiers) =>
        identifiers.Count <= MaxListedIdentifiers
            ? string.Join(", ", identifiers)
            : $"{identifiers.Count} integration(s) on this host";
}
