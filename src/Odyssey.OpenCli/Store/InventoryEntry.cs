using System.Text.Json.Nodes;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// One integration in the workspace inventory, tracked or not, identified by <c>(ecosystem, identifier)</c>.
/// The manifests that declare it are <see cref="OccurrenceRecord"/> rows.
/// </summary>
internal sealed record InventoryEntry
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>The package ecosystem (for example <c>nuget</c> or <c>npm</c>).</summary>
    public required string Ecosystem { get; init; }

    /// <summary>
    /// The identifier as written in the manifests, case-sensitive: the package id, or the bare host for a REST API.
    /// </summary>
    public required string Identifier { get; init; }

    /// <summary>
    /// The version in effect across the repository, resolved offline (<c>exactVersion ?? lockVersion ?? floor</c>).
    /// Null when only a scan can tell, for example an npm range with no lock file.
    /// </summary>
    public string? ResolvedVersion { get; init; }

    /// <summary>UTC time the integration was first discovered.</summary>
    public required DateTime DiscoveredAt { get; init; }

    /// <summary>UTC time the row was last updated.</summary>
    public required DateTime UpdatedAt { get; init; }

    /// <summary>
    /// Whether <c>scan</c> checks this integration for new versions. User intent: <c>discover</c> never
    /// changes it on an existing row, and a new integration starts tracked.
    /// </summary>
    public bool IsTracked { get; init; } = true;

    /// <summary>
    /// The feed URL versions are polled from, resolved by <c>discover</c> from the repository's
    /// <c>nuget.config</c>/<c>.npmrc</c>: the ecosystem default when nothing routes it elsewhere, or
    /// <see cref="string.Empty"/> for an ecosystem with no feed (such as <c>rest-api</c>).
    /// </summary>
    public string ResolvedFeedUrl { get; init; } = string.Empty;

    /// <summary>
    /// Ecosystem-namespaced context for the integration as a whole, not one manifest
    /// (e.g. <c>{ "npm": { "lockFileType": "pnpm" } }</c>); null when none applies.
    /// </summary>
    public JsonObject? Metadata { get; init; }

    /// <summary>
    /// UTC time enrichment sources were last looked up, or null if never or since a lookup that found none
    /// went stale: <c>discover</c>'s upsert clears it when the version of an integration without sources changes.
    /// </summary>
    public DateTime? EnrichmentSourcesDiscoveredAt { get; init; }

    /// <summary>Whether the last lookup found any enrichment source.</summary>
    public bool HasEnrichmentSources { get; init; }
}
