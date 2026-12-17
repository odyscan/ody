using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Output;
using Spectre.Console;
using Odyssey.NuGet;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>Renders the <c>ody scan</c> result as a table and summary lines.</summary>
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
            var failed = table.MoreFailed > 0 ? $"; {Counted.Of(table.MoreFailed, "failed scan")}: ody scan --json" : string.Empty;
            console.WriteLine($"and {table.MoreRows} more that need action: ody report list{failed}");
        }

        string?[] rest =
        [
            Counted.IfAny(table.Upgrades, "other upgrade") is { } upgrades
                ? context.Mark(Ink.Dim, $"{upgrades} with no known breaking change: ody report list") : null,
            table.Frozen > 0 ? context.Mark(Ink.Dim, $"{table.Frozen} frozen with an upgrade held back: ody report list --all") : null,
            table.Notices > 0 ? context.Mark(Ink.Dim, $"{table.Notices} with a notice on its current version: ody report list") : null,
            table.UpToDate > 0 ? $"{table.UpToDate} {context.Mark(Ink.Good, "up to date")}" : null,
        ];
        foreach (var line in rest.OfType<string>())
        {
            console.MarkupLine(line);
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
            table.AddRow(
                Markup.Escape(result.Entry.Ecosystem),
                Markup.Escape(result.Entry.Identifier),
                Markup.Escape(string.IsNullOrEmpty(result.Entry.ResolvedVersion) ? "-" : result.Entry.ResolvedVersion),
                context.Mark(result.IsFailed ? Ink.Warning : null, result.StatusWord),
                result.VersionsFound.ToString(),
                result.ReportsCreated.ToString());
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

        console.MarkupLine(context.Mark(Ink.Dim, $"Scanned {outcome.Results.Count} integration(s) in {outcome.RepositoryPath}"));

        if (outcome.Results.Count == 0)
        {
            console.WriteLine("No integrations found. Run 'ody discover' first.");
            WriteTransitive(context, console, outcome.Transitive);
            context.Out.Flush();
            return;
        }

        WriteTable(context, console, outcome);

        var counts = ScanSummaryCounts.From(outcome.Results);
        console.MarkupLine(context.Mark(Ink.Dim, $"Total: {counts.Scanned} scanned, {counts.WithNewVersions} with new versions, {counts.TotalReports} report(s), {outcome.PrunedReports} pruned, {counts.Failed} failed"));

        if (counts.Suppressed > 0 || counts.Overrides > 0)
        {
            console.MarkupLine(context.Mark(Ink.Dim, $"Frozen: {counts.Suppressed} suppressed (frozen), {counts.Overrides} security override(s)"));
        }

        if (counts.Vulnerable > 0)
        {
            var overridesNote = counts.Overrides > 0
                ? $" (including {counts.Overrides} freeze override(s))"
                : string.Empty;
            console.WriteLine($"Security: {counts.Vulnerable} package(s) with a security advisory{overridesNote}");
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
            console.MarkupLine(context.Mark(Ink.Dim, $"Release notes found for {notesRecovered} stored version(s) that had none"));
        }

        var notesUpgraded = outcome.Results.Sum(r => r.NotesUpgraded);
        if (notesUpgraded > 0)
        {
            console.MarkupLine(context.Mark(Ink.Dim, $"Release notes improved for {notesUpgraded} stored version(s)"));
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
            console.WriteLine($"    {source.VersionsWithoutNotes} version(s) have no release notes");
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
            WritePlain(console, $"{gap.Versions} version(s) without notes: {gap.Reason}");
            WritePlain(console, $"    most in: {string.Join(", ", named)}");
        }
    }

    private static void WriteTransitive(OutputContext context, IAnsiConsole console, TransitiveScanSummary transitive)
    {
        var result = transitive.Result;
        if (result.Checked > 0)
        {
            console.MarkupLine(context.Mark(Ink.Dim, $"Transitive: {result.Checked} checked, {result.Vulnerable} with a security advisory"));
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
            var hint = transitive.NoLockFile.Contains(NuGetEcosystem.Key, StringComparer.OrdinalIgnoreCase)
                ? context.Mark(Ink.Dim, " (for NuGet, set RestorePackagesWithLockFile to write packages.lock.json)")
                : string.Empty;
            console.MarkupLine(
                $"{context.Mark(Ink.Warning, $"⚠ no lock file for {string.Join(", ", transitive.NoLockFile)}")}{Markup.Escape(": transitive packages not checked for advisories")}{hint}");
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
            WritePlain(console, $"  {report.Denial.Host} — {report.Denial.Reason.Description}");
            WritePlain(console, $"    declared in: {report.Denial.DeclaringConfigPath}");

            if (report.Identifiers.Count > 0)
            {
                WritePlain(console, $"    affected: {FormatAffected(report.Identifiers)}");
            }

            Fix(context, console, report.Remedy.WithoutControlCharacters());
        }
    }

    /// <summary>A warning: its <paramref name="head"/> in the warning ink, the <paramref name="rest"/> plain.</summary>
    private static void Warn(OutputContext context, IAnsiConsole console, string head, string rest) =>
        console.MarkupLine($"{context.Mark(Ink.Warning, head)}{Markup.Escape(rest)}");

    private static void Fix(OutputContext context, IAnsiConsole console, string remedy) =>
        console.MarkupLine(context.Mark(Ink.Dim, $"    fix: {remedy}"));

    private static string FormatAffected(IReadOnlyList<string> identifiers) =>
        identifiers.Count <= MaxListedIdentifiers
            ? string.Join(", ", identifiers)
            : $"{identifiers.Count} integration(s) on this host";

    private static void WritePlain(IAnsiConsole console, string line) =>
        console.WriteLine(line.WithoutControlCharacters());
}
