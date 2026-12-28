using System.Globalization;
using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Digest;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>The JSON envelope every change-report command writes, so their shapes can't drift apart.</summary>
internal static class ReportEnvelopeJsonWriter
{
    public static void Write(
        TextWriter output,
        string commandLabel,
        string repositoryPath,
        IReadOnlyList<ChangeReportRecord> reports,
        bool pretty,
        ReportBody body,
        bool includeSummary) =>
        Write(output, Build(commandLabel, repositoryPath, reports, body, includeSummary), pretty);

    /// <summary>The envelope, for a command that adds fields of its own before writing it.</summary>
    public static JsonObject Build(
        string commandLabel,
        string repositoryPath,
        IReadOnlyList<ChangeReportRecord> reports,
        ReportBody body,
        bool includeSummary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        ArgumentNullException.ThrowIfNull(reports);

        var items = new JsonArray();
        foreach (var report in reports)
        {
            var item = Row(report);
            if (body != ReportBody.None)
            {
                item["freezeNote"] = report.FreezeNote;
                item["releasedAt"] = ReleasedAt(report);
                item["manifestPaths"] = new JsonArray([.. (report.Content.ManifestPaths ?? []).Select(path => (JsonNode)path)]);
                item["licenseChange"] = LicenseChange(report);
                item["removedApis"] = RemovedApis(report);
                item["unresolved"] = Unresolved(UnresolvedUpgrade.Of(report), versions => new JsonArray([.. versions.Select(v => (JsonNode)v)]));
            }

            switch (body)
            {
                case ReportBody.Markdown:
                    item["markdown"] = report.ToMarkdown();
                    break;
                case ReportBody.Digest:
                    item["digest"] = DigestJson(report.Digest());
                    break;
            }
            items.Add(item);
        }

        var root = new JsonObject
        {
            ["command"] = commandLabel,
            ["path"] = repositoryPath,
            ["reports"] = items,
        };

        if (includeSummary)
        {
            root["summary"] = new JsonObject
            {
                ["total"] = reports.Count,
                ["suppressed"] = reports.Count(r => r.IsSuppressed),
            };
        }

        return root;
    }

    public static void Write(TextWriter output, JsonObject envelope, bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(envelope);

        output.WriteLine(envelope.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }

    /// <summary>
    /// What ody could not find for the upgrade, or null when nothing is missing. <paramref name="versions"/> writes the
    /// versions without notes, which the handoff only counts.
    /// </summary>
    public static JsonObject? Unresolved(UnresolvedUpgrade? unresolved, Func<IReadOnlyList<string>, JsonNode> versions) =>
        unresolved is null
            ? null
            : new JsonObject
            {
                ["versionsWithoutNotes"] = versions(unresolved.VersionsWithoutNotes),
                ["majorsWithoutGuide"] = new JsonArray([.. unresolved.MajorsWithoutGuide.Select(major => (JsonNode)major)]),
                ["candidateUrls"] = new JsonArray([.. unresolved.CandidateUrls.Select(url => (JsonNode)url)]),
            };

    private static JsonObject DigestJson(ReportDigest digest) => new()
    {
        ["advisories"] = new JsonArray([.. digest.Advisories.Select(a => (JsonNode)new JsonObject
        {
            ["id"] = a.Id,
            ["severity"] = a.Severity,
            ["cvssScore"] = a.CvssScore,
            ["summary"] = a.Summary,
            ["fixedVersion"] = a.FixedVersion,
            ["url"] = a.Url,
        })]),
        ["migrationGuides"] = new JsonArray([.. digest.MigrationGuides.Select(g => (JsonNode)new JsonObject
        {
            ["major"] = g.Major,
            ["url"] = g.Url,
        })]),
        ["breakingChanges"] = Entries(digest.BreakingChanges),
        ["deprecations"] = Entries(digest.Deprecations),
        ["compatibilityNotes"] = Entries(digest.CompatibilityNotes),
        ["moreBreakingChanges"] = digest.MoreBreakingChanges,
        ["moreDeprecations"] = digest.MoreDeprecations,
        ["moreCompatibilityNotes"] = digest.MoreCompatibilityNotes,
        ["newFeatures"] = digest.NewFeatures,
        ["migrationSteps"] = digest.MigrationSteps,
        ["versions"] = digest.Versions,
        ["versionsWithNotes"] = digest.VersionsWithNotes,
        ["notesGaps"] = new JsonArray([.. digest.NotesGaps.Select(g => (JsonNode)new JsonObject
        {
            ["reason"] = g.Reason,
            ["versions"] = g.Versions,
        })]),
    };

    private static string? ReleasedAt(ChangeReportRecord report) =>
        report.Content.ReleasedAt == ChangeReportContent.NoReleaseDate
            ? null
            : report.Content.ReleasedAt.ToString("o", CultureInfo.InvariantCulture);

    private static JsonObject? LicenseChange(ChangeReportRecord report) =>
        report.Content.Report.Metadata.LicenseChange is { } license
            ? new JsonObject { ["from"] = license.From, ["to"] = license.To }
            : null;

    /// <summary>Every type or import path that lost names, where the text shows only the first. No members means all of it.</summary>
    private static JsonArray RemovedApis(ChangeReportRecord report) =>
        new([.. report.Content.Report.Metadata.RemovedApis.Select(removed => (JsonNode)new JsonObject
        {
            ["type"] = removed.Type,
            ["isImportPath"] = removed.IsImportPath,
            ["members"] = new JsonArray([.. removed.Members.Select(member => (JsonNode)member)]),
            ["file"] = removed.File,
        })]);

    private static JsonArray Entries(IReadOnlyList<DigestEntry> entries) =>
        new([.. entries.Select(e => (JsonNode)new JsonObject { ["version"] = e.Version, ["text"] = e.Text })]);

    /// <summary>
    /// One report as JSON. <c>registryStanding</c> is empty on a report that grades a version change rather than
    /// the current version; <c>transitive</c> means resolved by the lock files but declared by no manifest.
    /// </summary>
    private static JsonObject Row(ChangeReportRecord report) => new()
    {
        ["ecosystem"] = report.Ecosystem,
        ["package"] = report.Identifier,
        ["fromVersion"] = report.FromVersion,
        ["toVersion"] = report.ToVersion,
        ["severity"] = report.Severity,
        ["status"] = report.Status,
        ["registryStanding"] = report.Content.Standing?.Word ?? string.Empty,
        ["transitive"] = report.IsTransitive,
        ["compareUrl"] = report.Content.CompareUrl,
        ["publicApiNotCompared"] = report.Content.PublicApiNotCompared,
        ["generatedAt"] = report.GeneratedAt.ToString("o", CultureInfo.InvariantCulture),
    };
}
