using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Abstractions.Versioning;
using Odyssey.Reporting.Changelogs;
using Odyssey.Reporting.Models;
using NuGet.Versioning;

namespace Odyssey.Reporting.Generators;

/// <summary>
/// Builds a change report from fixed rules: changelog lines sorted into categories, the two ends' registry
/// metadata compared by the ecosystem's <see cref="IVersionMetadataComparer"/>, and severity from the semver
/// bump and what the notes say.
/// </summary>
public sealed class RuleBasedReportGenerator(
    ILogger<RuleBasedReportGenerator> logger,
    IEnumerable<IVersionMetadataComparer> comparers) : IReportGenerator
{
    private readonly ILogger<RuleBasedReportGenerator> _logger = logger;
    private readonly IReadOnlyDictionary<string, IVersionMetadataComparer> _comparers = comparers.ByEcosystem();

    public async Task<ChangeReportResult> GenerateAsync(
        ReportRequest request,
        CancellationToken cancellationToken)
    {
        using var activity = ReportingTelemetry.Source.StartActivity(ReportingTelemetry.GenerateSpanName);
        activity?.SetTag("integration.name", request.IntegrationName);
        activity?.SetTag("version.from", request.FromVersion);
        activity?.SetTag("version.to", request.ToVersion);
        activity?.SetTag("changelog.count", request.VersionChangelogs.Count);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            _logger.LogInformation(
                "Generating report for {IntegrationName} from {FromVersion} to {ToVersion} with {ChangelogCount} version changelogs",
                request.IntegrationName,
                request.FromVersion,
                request.ToVersion,
                request.VersionChangelogs.Count);

            var versions = request.VersionChangelogs
                .Select(c => (c.VersionString, Changes: c.Classify()))
                .ToList();
            var classification = ChangelogClassification.Combine([.. versions.Select(v => v.Changes)]);

            var registry = CompareRegistryMetadata(request);
            string[] breakingChanges = [.. classification.BreakingChanges, .. registry.BreakingChanges];
            var newFeatures = classification.NewFeatures;

            RemovedApi[] removedApis = [.. request.PublicApi.Removed];
            string[] deprecations = [.. classification.Deprecations, .. request.PublicApi.Obsoleted];

            var severity = Graded(request, breakingChanges.Length + removedApis.Length, classification.MigrationSteps.Length);
            string[] apiPart = removedApis.Length == 0 ? [] : [$"API removed from {Places(removedApis)}"];
            var summary = ChangeReportSummary.Format(request, severity, breakingChanges.Length, newFeatures.Length, apiPart);

            var metadata = new ChangeReportMetadata(
                BreakingChanges: breakingChanges,
                Deprecations: deprecations,
                NewFeatures: newFeatures,
                MigrationSteps: classification.MigrationSteps
            )
            {
                CompatibilityNotes = [.. registry.CompatibilityNotes],
                RemovedApis = removedApis,
                BreakingChangeVersions = versions
                    .SelectMany(v => v.Changes.BreakingChanges, (v, text) => (text, v.VersionString))
                    .DistinctBy(b => b.text, StringComparer.Ordinal)
                    .ToDictionary(b => b.text, b => b.VersionString, StringComparer.Ordinal),
                Versions = [.. request.VersionChangelogs.Select(Reported)],
                LicenseChange = registry.LicenseChange,
            };

            _logger.LogInformation(
                "Report generated: {Summary}, Severity: {Severity}, Breaking: {BreakingCount}, Deprecations: {DeprecationCount}, Features: {FeatureCount}",
                summary,
                severity,
                breakingChanges.Length,
                deprecations.Length,
                newFeatures.Length);

            SetOutcomeTags(activity, metadata, severity);
            SetChangelogSignalTags(activity, classification.Signals);
            activity?.SetStatus(ActivityStatusCode.Ok);
            OdysseyMetrics.ReportsGenerated.Add(1);

            return new ChangeReportResult(summary, severity, metadata);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private static string Places(RemovedApi[] removed) => string.Join(" and ", removed
        .GroupBy(api => api.IsImportPath)
        .OrderByDescending(kind => kind.Key)
        .Select(kind => $"{kind.Count()} {(kind.Key ? "import path(s)" : "type(s)")}"));

    private static void SetOutcomeTags(Activity? activity, ChangeReportMetadata metadata, Severity severity)
    {
        activity?.SetTag("change.breaking_count", metadata.BreakingChanges.Length);
        activity?.SetTag("change.removed_api_count", metadata.RemovedApis.Length);
        activity?.SetTag("change.warning_count", metadata.Deprecations.Length);
        activity?.SetTag("change.info_count", metadata.NewFeatures.Length);
        activity?.SetTag("report.severity", severity.ToString());
    }

    private static ReportedVersion Reported(VersionChangelog changelog) =>
        new(
            changelog.VersionString,
            changelog.ReleaseDate == DateTime.MinValue ? null : AsUtc(changelog.ReleaseDate),
            changelog.NotesUrl.Length == 0 ? null : changelog.NotesUrl);

    private static DateTime AsUtc(DateTime date) =>
        date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime();

    private VersionMetadataComparison CompareRegistryMetadata(ReportRequest request) =>
        request.VersionChangelogs.Count > 0 && _comparers.TryGetValue(request.Ecosystem, out var comparer)
            ? comparer.Compare(
                new VersionMetadata(request.FromVersion, request.BaselineMetadata),
                new VersionMetadata(request.ToVersion, request.VersionChangelogs[^1].Metadata))
            : VersionMetadataComparison.None;

    /// <summary>
    /// Critical on any breaking change. A breaking bump is High only with migration steps, a migration guide for a
    /// crossed major, or notes or guides nobody could read; otherwise the bump grades it.
    /// </summary>
    private Severity Graded(ReportRequest request, int breakingChanges, int migrationSteps)
    {
        if (breakingChanges > 0)
        {
            return Severity.Critical;
        }

        var bump = DetermineSemverBump(request);
        var mayBreak = migrationSteps > 0 || request.MayHaveMajorMigrationGuide || request.HasUnreadPrereleaseNotes;
        return bump == Severity.High && !mayBreak && CrossedLinesWereRead(request) ? Severity.Medium : bump;
    }

    /// <summary>
    /// True when each line the upgrade crosses has its stable first release in the report, and every first
    /// release there, prereleases included, has notes: only then does finding no break mean none. Every
    /// major counts as crossed; a 0.x line counts only when a version of it is in the report.
    /// </summary>
    private static bool CrossedLinesWereRead(ReportRequest request)
    {
        var fromLine = ReleaseLine.StartOf(NuGetVersion.Parse(request.FromVersion));
        var toLine = ReleaseLine.StartOf(NuGetVersion.Parse(request.ToVersion));
        bool IsCrossed(NuGetVersion line) => line > fromLine && line <= toLine;

        var crossed = request.VersionChangelogs
            .Select(c => (Version: ReleaseLine.ParseOrNull(c.VersionString), c.Notes))
            .Where(c => c.Version is not null)
            .Select(c => (Version: c.Version!, Line: ReleaseLine.StartOf(c.Version!), c.Notes))
            .Where(c => IsCrossed(c.Line))
            .ToList();
        var firstReleases = crossed.Where(c => c.Version.Version == c.Line.Version).ToList();

        var everyFirstReleaseHasNotes = firstReleases.All(c => c.Notes.Any(note => !string.IsNullOrWhiteSpace(note)));
        var releasedLines = firstReleases.Where(c => !c.Version.IsPrerelease).Select(c => c.Line).ToHashSet();
        var targetLineReleased = releasedLines.Contains(toLine);
        var everyReportedLineReleased = crossed.All(c => releasedLines.Contains(c.Line));
        var everyMajorReleased = Enumerable.Range(fromLine.Major + 1, toLine.Major - fromLine.Major)
            .All(major => releasedLines.Contains(new NuGetVersion(major, 0, 0)));
        return everyFirstReleaseHasNotes && targetLineReleased && everyReportedLineReleased && everyMajorReleased;
    }

    private Severity DetermineSemverBump(ReportRequest request)
    {
        try
        {
            var fromVersion = NuGetVersion.Parse(request.FromVersion);
            var toVersion = NuGetVersion.Parse(request.ToVersion);

            if (ReleaseLine.StartOf(toVersion) > ReleaseLine.StartOf(fromVersion))
            {
                return Severity.High;
            }

            return toVersion.Minor > fromVersion.Minor ? Severity.Medium : Severity.Low;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not parse the versions as semantic versions; using Medium severity.");
            return Severity.Medium;
        }
    }

    /// <summary>
    /// Records which signal classified each changelog line, so a changelog style that stops matching
    /// shows up as a falling rate instead of a quietly empty report.
    /// </summary>
    private static void SetChangelogSignalTags(Activity? activity, ChangelogSignalCounts signals)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("changelog.lines_scanned", signals.LinesScanned);
        activity.SetTag("changelog.lines_classified", signals.LinesClassified);
        activity.SetTag("changelog.signal.section", signals.Section);
        activity.SetTag("changelog.signal.breaking_marker", signals.BreakingMarker);
        activity.SetTag("changelog.signal.imperative", signals.Imperative);
        activity.SetTag("changelog.signal.verb", signals.Verb);
        activity.SetTag("changelog.signal.conventional", signals.Conventional);
        activity.SetTag("changelog.signal.label", signals.Label);
        activity.SetTag("changelog.signal.bare_verb", signals.BareVerb);
    }
}
