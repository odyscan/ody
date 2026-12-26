using System.Text.Json.Nodes;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>
/// <c>ody handoff --json</c>: the index as data. Each entry is a <c>report list</c> row plus why it matters and the
/// command that shows it; <c>migrationGuides</c> has each guide once with its packages; <c>more</c> names the upgrades
/// the text shrank; <c>document</c> is the text itself.
/// </summary>
internal static class HandoffJson
{
    public static JsonObject Build(string repositoryPath, IReadOnlyList<ChangeReportRecord> reports, HandoffDocument document)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(document);

        var envelope = ReportEnvelopeJsonWriter.Build(
            HandoffCommand.CommandLabel, repositoryPath, [.. document.Entries.Select(e => e.Report)], ReportBody.None,
            includeSummary: false);

        var rows = envelope["reports"]!.AsArray();
        for (var i = 0; i < document.Entries.Count; i++)
        {
            var entry = document.Entries[i];
            var row = rows[i]!.AsObject();
            row["advisories"] = new JsonArray([.. entry.Report.Content.SecurityAdvisories.Select(a => (JsonNode)new JsonObject
            {
                ["id"] = a.Id,
                ["severity"] = HandoffEntry.Band(a),
            })]);
            row["breakingChanges"] = new JsonObject
            {
                ["count"] = entry.BreakingChanges,
                ["versions"] = new JsonArray([.. entry.BreakingVersions.Select(v => (JsonNode)v)]),
            };
            row["removedApis"] = entry.RemovedApis;
            row["deprecations"] = entry.Deprecations;
            row["compatibilityNotes"] = entry.CompatibilityNotes;
            row["unresolved"] = ReportEnvelopeJsonWriter.Unresolved(entry.Unresolved, versions => versions.Count);
            row["show"] = entry.ShowCommand;
        }

        envelope["migrationGuides"] = new JsonArray([.. document.Guides.Select(g => (JsonNode)new JsonObject
        {
            ["major"] = g.Guide.Major,
            ["url"] = g.Guide.Url,
            ["packages"] = new JsonArray([.. g.Packages.Select(p => (JsonNode)p)]),
        })]);
        envelope["more"] = new JsonObject
        {
            ["count"] = document.Shrunk.Count,
            ["packages"] = new JsonArray([.. document.Shrunk.Select(e => (JsonNode)e.Report.Package)]),
        };
        envelope["summary"] = new JsonObject
        {
            ["total"] = reports.Count,
            ["suppressed"] = reports.Count(r => r.IsSuppressed),
        };
        envelope["document"] = document.Text;
        return envelope;
    }
}
