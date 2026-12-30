using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Writes and retires the transitive reports: one per vulnerable pair no integration covers, graded by its worst
/// advisory, from what the <see cref="AdvisoryScanPass"/> just stored. A clean check or a pair no file names any
/// longer retires its report. A check that could not run keeps the report it stated before: unavailable is never
/// clean.
/// </summary>
internal sealed class TransitiveReportPass(
    ChangeReportStore reports,
    OsvAdvisoryGate advisories,
    Ecosystems ecosystems,
    ILogger<TransitiveReportPass> logger)
{
    private static readonly Counter<long> VulnerableCounter =
        OpenCliTelemetry.Meter.CreateCounter<long>(
            "odyssey.scan.transitive_vulnerable",
            unit: "{package}",
            description: "Transitive packages found with a security advisory.");

    /// <summary>
    /// The OSV-indexed ecosystems among <paramref name="tracked"/> with no lock file: their dependency trees are
    /// unknown, so their transitive packages go unchecked.
    /// </summary>
    public IReadOnlyList<string> NoLockFile(IEnumerable<string> tracked, IReadOnlyList<string> locked) =>
    [
        .. tracked
            .Where(e => advisories.IsOsvIndexed(e) && !locked.Contains(e, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal),
    ];

    public async Task<TransitiveScanResult> RunAsync(
        IReadOnlyList<TransitivePackageRecord> packages,
        DiscoveryFilter scope,
        bool checkAdvisories,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(scope);

        using var activity = OpenCliTelemetry.Source.StartActivity("scan.transitive-reports");
        activity?.SetTag("package.count", packages.Count);

        var stored = await ExistingReportsAsync(scope, cancellationToken).ConfigureAwait(false);
        var keyComparer = TransitivePackages.KeyComparer(ecosystems.IdentifierComparer);
        var resolved = packages.Select(p => (p.Ecosystem, p.Identifier, p.Version)).ToHashSet(keyComparer);
        var existing = stored
            .GroupBy(Key, keyComparer)
            .Where(sameVersion => resolved.Contains(sameVersion.Key))
            .ToDictionary(sameVersion => sameVersion.Key, sameVersion => sameVersion.First(), keyComparer);
        var retire = stored.Except(existing.Values).ToList();

        var (write, cleared, result) = await SortAllAsync(packages, checkAdvisories, existing, cancellationToken)
            .ConfigureAwait(false);
        retire.AddRange(cleared);

        await reports.UpsertAsync(write, retire, cancellationToken).ConfigureAwait(false);
        LogRetired(retire);
        Record(activity, result, retired: retire.Count);
        return result;
    }

    private async Task<List<ChangeReportRecord>> ExistingReportsAsync(
        DiscoveryFilter scope,
        CancellationToken cancellationToken) =>
        [
            .. (await reports.ListAsync(cancellationToken).ConfigureAwait(false))
                .Where(r => r.IsOnUncoveredVersion && scope.Matches(r.Ecosystem, r.Identifier)),
        ];

    private static (string Ecosystem, string Identifier, string Version) Key(ChangeReportRecord report) =>
        (report.Ecosystem, report.Identifier, report.FromVersion);

    /// <summary>
    /// Looks up each eligible package and sorts it: the reports to write, the standing reports a clean lookup
    /// clears, and the counts.
    /// </summary>
    private async Task<(List<ChangeReportRecord> Write, List<ChangeReportRecord> Cleared, TransitiveScanResult Result)>
        SortAllAsync(
            IReadOnlyList<TransitivePackageRecord> packages,
            bool checkAdvisories,
            Dictionary<(string, string, string), ChangeReportRecord> existing,
            CancellationToken cancellationToken)
    {
        List<ChangeReportRecord> write = [], cleared = [];
        int checkedCount = 0, notChecked = 0, privateFeed = 0, created = 0;
        foreach (var package in packages)
        {
            var lookup = await LookupIfEligibleAsync(package, checkAdvisories, cancellationToken).ConfigureAwait(false);
            if (lookup is not { Checked: true })
            {
                notChecked++;
                if (lookup is null && checkAdvisories && advisories.IsOsvIndexed(package.Ecosystem))
                {
                    privateFeed++;
                }

                continue;
            }

            checkedCount++;
            var standing = existing.GetValueOrDefault((package.Ecosystem, package.Identifier, package.Version));
            created += Sort(package, lookup.Value, standing, write, cleared) ? 1 : 0;
        }

        return (write, cleared, new TransitiveScanResult(checkedCount, write.Count, created, notChecked, privateFeed));
    }

    /// <summary>The package's advisory lookup, or null when checks are off or the package is not eligible.</summary>
    private async Task<AdvisoryLookup?> LookupIfEligibleAsync(
        TransitivePackageRecord package,
        bool checkAdvisories,
        CancellationToken cancellationToken)
    {
        if (!checkAdvisories || !advisories.IsEligible(package.Ecosystem, package.Version, package.SourceFeedUrl))
        {
            return null;
        }

        return await advisories
            .LookupAsync(package.Ecosystem, package.Identifier, package.Version, cancellationToken)
            .ConfigureAwait(false);
    }

    private void LogRetired(List<ChangeReportRecord> retire)
    {
        foreach (var row in retire)
        {
            logger.LogDebug(
                "Retired transitive report {Ecosystem}/{Name} {Version}.",
                row.Ecosystem,
                row.Identifier,
                row.FromVersion);
        }
    }

    private static void Record(Activity? activity, TransitiveScanResult result, int retired)
    {
        if (result.Vulnerable > 0)
        {
            VulnerableCounter.Add(result.Vulnerable);
        }

        activity?.SetTag("transitive.checked", result.Checked);
        activity?.SetTag("transitive.vulnerable", result.Vulnerable);
        activity?.SetTag("transitive.not_checked", result.NotChecked);
        activity?.SetTag("transitive.retired", retired);
    }

    /// <summary>Writes a finding, or retires the standing report on a clean lookup; true for a new report.</summary>
    private static bool Sort(
        TransitivePackageRecord package,
        AdvisoryLookup lookup,
        ChangeReportRecord? standing,
        List<ChangeReportRecord> write,
        List<ChangeReportRecord> retire)
    {
        if (lookup.Advisories.Count == 0)
        {
            if (standing is not null)
            {
                retire.Add(standing);
            }
            return false;
        }

        var inStoredSpelling = standing is null
            ? package
            : package with { Identifier = standing.Identifier, Version = standing.FromVersion };
        write.Add(Report(inStoredSpelling, lookup.Advisories));
        return standing is null;
    }

    private static ChangeReportRecord Report(TransitivePackageRecord package, IReadOnlyList<SecurityAdvisory> found) =>
        ChangeReportRecord.OnCurrentVersion(
            integrationId: null,
            package.Ecosystem,
            package.Identifier,
            package.Version,
            new CurrentVersionContent(
                TransitiveReportSummary.Build(package.Identifier, package.Version, package.Files, found.Count),
                Severity.Low.GradedBy(found),
                package.Files,
                found));
}
