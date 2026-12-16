using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Spectre.Console;
using Odyssey.NuGet;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>Renders the <c>ody scan</c> result as a table and summary lines.</summary>
internal static class ScanTextWriter
{
    private const int MaxListedIdentifiers = 3;

    /// <summary>Rows in the table, so the summary stays under 40 lines whatever the number of packages.</summary>
    public const int MaxRows = 15;

    /// <summary>
    /// Lists the integrations that need action, worst first: a failed scan, an advisory, a known breaking change or a
    /// removed version. The rest are counted, since a major bump alone grades High and would fill the table.
    /// </summary>
    private static void WriteTable(OutputContext context, IAnsiConsole console, ScanOutcome outcome)
    {
        if (outcome.OpenReports is null)
        {
            WriteRows(context, console, [.. outcome.OrderedResults]);
            return;
        }

        var reports = outcome.OpenReports
            .Where(r => r.IntegrationId is not null && !r.IsSuppressed)
            .ToLookup(r => r.IntegrationId!.Value);
        var actionable = outcome.OrderedResults
            .Where(result => NeedsAction(result, reports[result.Entry.Id]))
            .OrderByDescending(result => result.IsFailed)
            .ThenByDescending(result => reports[result.Entry.Id].Select(r => r.Content.Report.Severity).DefaultIfEmpty().Max())
            .ToList();

        WriteRows(context, console, [.. actionable.Take(MaxRows)]);

        if (actionable.Count > MaxRows)
        {
            console.WriteLine($"and {actionable.Count - MaxRows} more that need action: ody report list");
        }

        var rest = outcome.Results.Except(actionable).ToList();
        var upgrades = rest.Count(result => reports[result.Entry.Id].Any(r => !r.IsCurrentVersionReport));
        if (upgrades > 0)
        {
            console.WriteLine(
                $"{upgrades} other {(upgrades == 1 ? "upgrade" : "upgrades")} with no known breaking change: ody report list");
        }

        if (rest.Count > upgrades)
        {
            console.WriteLine($"{rest.Count - upgrades} up to date");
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
            table.AddEscapedRow(
                result.Entry.Ecosystem,
                result.Entry.Identifier,
                string.IsNullOrEmpty(result.Entry.ResolvedVersion) ? "-" : result.Entry.ResolvedVersion,
                result.StatusWord,
                result.VersionsFound.ToString(),
                result.ReportsCreated.ToString());
        }

        console.Write(table);
    }

    private static bool NeedsAction(ScanIntegrationResult result, IEnumerable<ChangeReportRecord> reports) =>
        result.IsFailed
        || result.Vulnerable > 0
        || reports.Any(r => r.CarriesAdvisory
            || r.Content.Report.Metadata.BreakingChanges.Length > 0
            || RegistryStandingGrade.Band(r.Content.Standing) == ReportBand.Critical);

    public static void Write(OutputContext context, ScanOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome.RepositoryPath);
        ArgumentNullException.ThrowIfNull(outcome.Results);
        ArgumentNullException.ThrowIfNull(outcome.CredentialDenials);
        ArgumentNullException.ThrowIfNull(outcome.Transitive);

        var console = context.CreateConsole();

        console.WriteLine($"Scanned {outcome.Results.Count} integration(s) in {outcome.RepositoryPath}");

        if (outcome.Results.Count == 0)
        {
            console.WriteLine("No integrations found. Run 'ody discover' first.");
            WriteTransitive(console, outcome.Transitive);
            context.Out.Flush();
            return;
        }

        WriteTable(context, console, outcome);

        var counts = ScanSummaryCounts.From(outcome.Results);
        console.WriteLine($"Total: {counts.Scanned} scanned, {counts.WithNewVersions} with new versions, {counts.TotalReports} report(s), {outcome.PrunedReports} pruned, {counts.Failed} failed");

        if (counts.Suppressed > 0 || counts.Overrides > 0)
        {
            console.WriteLine($"Frozen: {counts.Suppressed} suppressed (frozen), {counts.Overrides} security override(s)");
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
            console.WriteLine($"⚠ advisory check unavailable — {counts.NotChecked} integration(s) not checked");
        }

        WriteTransitive(console, outcome.Transitive);
        WriteCredentialDenials(console, outcome.CredentialDenials, counts.CredentialDenied);
        WriteParkedSources(console, outcome.ParkedSources);
        WriteNotesGaps(console, outcome.NotesGaps);

        var notesRecovered = outcome.Results.Sum(r => r.NotesRecovered);
        if (notesRecovered > 0)
        {
            console.WriteLine($"Release notes found for {notesRecovered} stored version(s) that had none");
        }

        var notesUpgraded = outcome.Results.Sum(r => r.NotesUpgraded);
        if (notesUpgraded > 0)
        {
            console.WriteLine($"Release notes improved for {notesUpgraded} stored version(s)");
        }

        context.Out.Flush();
    }

    private static void WriteParkedSources(IAnsiConsole console, IReadOnlyList<ParkedSourceSummary> parked)
    {
        foreach (var source in parked)
        {
            console.WriteLine(
                $"⚠ {source.SourceType} parked ({source.Reason.ReportText}) in {source.Integrations} integration(s)");
            console.WriteLine($"    {source.VersionsWithoutNotes} version(s) have no release notes");
            if (source.Remedy.Length > 0)
            {
                console.WriteLine($"    fix: {source.Remedy}");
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

    private static void WriteTransitive(IAnsiConsole console, TransitiveScanSummary transitive)
    {
        var result = transitive.Result;
        if (result.Checked > 0)
        {
            console.WriteLine($"Transitive: {result.Checked} checked, {result.Vulnerable} with a security advisory");
        }

        if (result.PrivateFeed > 0)
        {
            console.WriteLine($"⚠ {result.PrivateFeed} transitive package(s) on a private feed not checked for advisories");
        }

        var unavailable = result.NotChecked - result.PrivateFeed;
        if (unavailable > 0)
        {
            console.WriteLine($"⚠ advisory check unavailable — {unavailable} transitive package(s) not checked");
        }

        if (transitive.NoLockFile.Count > 0)
        {
            var hint = transitive.NoLockFile.Contains(NuGetEcosystem.Key, StringComparer.OrdinalIgnoreCase)
                ? " (for NuGet, set RestorePackagesWithLockFile to write packages.lock.json)"
                : string.Empty;
            console.WriteLine(
                $"⚠ no lock file for {string.Join(", ", transitive.NoLockFile)}: transitive packages not checked for advisories{hint}");
        }
    }

    private static void WriteCredentialDenials(
        IAnsiConsole console, IReadOnlyList<CredentialDenialReport> denials, int affectedIntegrations)
    {
        if (denials.Count == 0)
        {
            return;
        }

        console.WriteLine(
            $"⚠ credential not sent — {affectedIntegrations} integration(s) scanned without it");

        foreach (var report in denials)
        {
            WritePlain(console, $"  {report.Denial.Host} — {report.Denial.Reason.Description}");
            WritePlain(console, $"    declared in: {report.Denial.DeclaringConfigPath}");

            if (report.Identifiers.Count > 0)
            {
                WritePlain(console, $"    affected: {FormatAffected(report.Identifiers)}");
            }

            WritePlain(console, $"    fix: {report.Remedy}");
        }
    }

    private static string FormatAffected(IReadOnlyList<string> identifiers) =>
        identifiers.Count <= MaxListedIdentifiers
            ? string.Join(", ", identifiers)
            : $"{identifiers.Count} integration(s) on this host";

    private static void WritePlain(IAnsiConsole console, string line) =>
        console.WriteLine(line.WithoutControlCharacters());
}
