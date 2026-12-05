using System.Text.Json;
using System.Text.Json.Nodes;
using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// Writes a <see cref="TrackingReview"/> as one JSON object with the same summary and sections as
/// <see cref="TrackingReviewTextWriter"/>. Each integration also carries its <c>occurrences</c> and
/// <c>metadata</c>, so a script can rebuild the full discovery result.
/// </summary>
public static class TrackingReviewJsonWriter
{
    private static readonly JsonSerializerOptions CompactOptions = new() { WriteIndented = false };
    private static readonly JsonSerializerOptions PrettyOptions = new() { WriteIndented = true };

    public static void Write(
        TextWriter output,
        string command,
        string? path,
        TrackingReview review,
        bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ArgumentNullException.ThrowIfNull(review);

        var root = new JsonObject
        {
            ["command"] = command,
            ["path"] = path,
            ["summary"] = Summary(review.Groups),
            ["ecosystems"] = Ecosystems(review.Groups),
        };

        output.WriteLine(root.ToJsonString(pretty ? PrettyOptions : CompactOptions));
        output.Flush();
    }

    private static JsonObject Summary(IReadOnlyList<EcosystemGroup> groups) => new()
    {
        ["total"] = groups.Sum(g => g.Found),
        ["removed"] = groups.Sum(g => g.Removed),
        ["ecosystems"] = new JsonArray([.. groups.Select(SummaryEcosystem)]),
    };

    private static JsonObject SummaryEcosystem(EcosystemGroup group) => new()
    {
        ["ecosystem"] = group.Ecosystem,
        ["found"] = group.Found,
        ["new"] = group.New,
        ["updated"] = group.Updated,
        ["removed"] = group.Removed,
        ["tracked"] = group.Tracked,
    };

    private static JsonArray Ecosystems(IReadOnlyList<EcosystemGroup> groups)
    {
        var showScope = groups.Any(g => g.Rows.Any(r => !string.IsNullOrEmpty(r.Scope)));
        return new JsonArray([.. groups.Select(group => new JsonObject
        {
            ["ecosystem"] = group.Ecosystem,
            ["integrations"] = new JsonArray([.. group.Rows.Select(row => Integration(row, showScope))]),
        })]);
    }

    private static JsonObject Integration(ReviewRow row, bool showScope)
    {
        var manifests = new JsonArray();
        foreach (var manifest in row.Manifests)
            manifests.Add(manifest);

        var integration = new JsonObject
        {
            ["identifier"] = row.Identifier,
            ["version"] = row.ResolvedVersion,
            ["state"] = StateName(row.State),
            ["isTracked"] = row.IsTracked,
            ["frozen"] = FrozenName(row.FrozenState),
            ["manifests"] = manifests,
            ["metadata"] = row.Metadata?.DeepClone(),
            ["occurrences"] = Occurrences(row),
        };

        if (showScope)
            integration["scope"] = string.IsNullOrEmpty(row.Scope) ? null : row.Scope;

        return integration;
    }

    private static JsonArray Occurrences(ReviewRow row)
    {
        var occurrences = new JsonArray();
        if (row.Occurrences is null)
            return occurrences;

        foreach (var occurrence in row.Occurrences)
        {
            occurrences.Add(new JsonObject
            {
                ["manifestPath"] = occurrence.ManifestPath,
                ["constraint"] = occurrence.Constraint,
                ["resolvedVersion"] = occurrence.ResolvedVersion,
                ["isFrozen"] = occurrence.IsFrozen,
                ["metadata"] = occurrence.Metadata?.DeepClone(),
            });
        }

        return occurrences;
    }

    private static string StateName(ReviewState state) => state switch
    {
        ReviewState.New => "new",
        ReviewState.Updated => "updated",
        ReviewState.Removed => "removed",
        _ => "unchanged",
    };

    private static string FrozenName(FrozenState state) => state switch
    {
        FrozenState.Frozen => "frozen",
        FrozenState.Partial => "partial",
        _ => "none",
    };
}
