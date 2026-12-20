using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// <see cref="ILocalStore"/> over the per-repository SQLite file at <see cref="OdysseyWorkspace.DatabasePath"/>.
/// </summary>
/// <remarks>
/// Raw <c>Microsoft.Data.Sqlite</c> rather than EF Core keeps the tool small and quick to start.
/// </remarks>
internal sealed partial class SqliteLocalStore : ILocalStore
{
    private readonly SqliteWorkspaceConnection _connection;

    /// <summary>
    /// Creates a store over a connection it shares with the other stores, so the schema is applied once.
    /// </summary>
    internal SqliteLocalStore(SqliteWorkspaceConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        _connection = connection;
    }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.initialize");

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<InventoryEntry> UpsertIntegrationAsync(InventoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.integration.upsert");
        activity?.SetTag("ecosystem", entry.Ecosystem);

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO integrations(id, ecosystem, identifier, resolved_version, discovered_at, updated_at, is_tracked, metadata, source_feed_url)
            VALUES ($id, $ecosystem, $identifier, $version, $discovered, $updated, $tracked, $metadata, $feed)
            ON CONFLICT(ecosystem, identifier) DO UPDATE SET
                enrichment_sources_discovered_at = CASE
                    WHEN resolved_version IS NOT excluded.resolved_version
                         AND NOT EXISTS (SELECT 1 FROM enrichment_sources WHERE integration_id = integrations.id)
                    THEN NULL
                    ELSE enrichment_sources_discovered_at
                END,
                resolved_version = excluded.resolved_version,
                updated_at       = excluded.updated_at,
                metadata         = excluded.metadata,
                source_feed_url  = excluded.source_feed_url
            RETURNING id, enrichment_sources_discovered_at;
            """;
        command.Parameters.AddWithValue("$id", entry.Id.ToString("D"));
        command.Parameters.AddWithValue("$ecosystem", entry.Ecosystem);
        command.Parameters.AddWithValue("$identifier", entry.Identifier);
        command.Parameters.AddWithValue("$version", (object?)entry.ResolvedVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$discovered", SqliteTimestamp.Format(entry.DiscoveredAt));
        command.Parameters.AddWithValue("$updated", SqliteTimestamp.Format(entry.UpdatedAt));
        command.Parameters.AddWithValue("$tracked", entry.IsTracked ? 1 : 0);
        command.Parameters.AddWithValue("$metadata", MetadataParam(entry.Metadata));
        command.Parameters.AddWithValue("$feed", entry.ResolvedFeedUrl);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Integrations upsert did not return an id.");
        }

        var storedId = Guid.Parse(reader.GetString(0));
        var enrichmentStamp = reader.IsDBNull(1) ? (DateTime?)null : SqliteTimestamp.Parse(reader.GetString(1));
        return entry with { Id = storedId, EnrichmentSourcesDiscoveredAt = enrichmentStamp };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InventoryEntry>> ListIntegrationsAsync(CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.integration.list");

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {IntegrationColumns}
            FROM integrations
            ORDER BY ecosystem, identifier;
            """;

        var results = new List<InventoryEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(ReadIntegration(reader));
        }
        return results;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InventoryEntry>> ListIntegrationsAsync(
        DiscoveryFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var all = await ListIntegrationsAsync(cancellationToken).ConfigureAwait(false);
        if (filter.IsUnrestricted)
        {
            return all;
        }
        return all.Where(e => filter.Matches(e.Ecosystem, e.Identifier)).ToList();
    }

    /// <inheritdoc />
    public async Task<int> DeleteIntegrationsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return 0;
        }

        using var activity = OpenCliTelemetry.Source.StartActivity("store.integration.prune");
        activity?.SetTag("requested", ids.Count);

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var placeholders = command.BindInList("$id", ids);
        command.CommandText = $"DELETE FROM integrations WHERE id IN ({placeholders});";

        var deleted = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        activity?.SetTag("deleted", deleted);
        return deleted;
    }

    /// <inheritdoc />
    public async Task<int> SetTrackingAsync(
        IReadOnlyCollection<Guid> ids,
        bool tracked,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return 0;
        }

        using var activity = OpenCliTelemetry.Source.StartActivity("store.integration.set_tracking");
        activity?.SetTag("requested", ids.Count);
        activity?.SetTag("tracked", tracked);

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var placeholders = command.BindInList("$id", ids);
        command.CommandText =
            $"UPDATE integrations SET is_tracked = $tracked, updated_at = $updated WHERE id IN ({placeholders});";
        command.Parameters.AddWithValue("$tracked", tracked ? 1 : 0);
        command.Parameters.AddWithValue("$updated", SqliteTimestamp.Format(DateTime.UtcNow));

        var updated = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        activity?.SetTag("updated", updated);
        return updated;
    }

    /// <inheritdoc />
    public async Task<InventoryEntry?> FindIntegrationByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.integration.find_by_id");

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {IntegrationColumns}
            FROM integrations
            WHERE id = $id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadIntegration(reader)
            : null;
    }

    /// <summary>
    /// The columns <see cref="ReadIntegration"/> reads by ordinal, so every integration SELECT uses this list.
    /// </summary>
    private const string IntegrationColumns =
        "id, ecosystem, identifier, resolved_version, discovered_at, updated_at, is_tracked, metadata, enrichment_sources_discovered_at, source_feed_url, " +
        "EXISTS (SELECT 1 FROM enrichment_sources WHERE integration_id = integrations.id)";

    private static InventoryEntry ReadIntegration(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        Ecosystem = reader.GetString(1),
        Identifier = reader.GetString(2),
        ResolvedVersion = reader.IsDBNull(3) ? null : reader.GetString(3),
        DiscoveredAt = SqliteTimestamp.Parse(reader.GetString(4)),
        UpdatedAt = SqliteTimestamp.Parse(reader.GetString(5)),
        IsTracked = reader.GetInt64(6) != 0,
        Metadata = ReadMetadata(reader, 7),
        EnrichmentSourcesDiscoveredAt = reader.IsDBNull(8) ? null : SqliteTimestamp.Parse(reader.GetString(8)),
        ResolvedFeedUrl = reader.GetString(9),
        HasEnrichmentSources = reader.GetInt64(10) != 0,
    };

    private static object MetadataParam(JsonObject? metadata) =>
        (object?)metadata?.ToJsonString() ?? DBNull.Value;

    private static JsonObject? ReadMetadata(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : JsonNode.Parse(reader.GetString(ordinal)) as JsonObject;

    private static async Task DeleteForIntegrationAsync(
        SqliteTransaction transaction, string deleteSql, Guid integrationId, CancellationToken cancellationToken)
    {
        await using var delete = transaction.Connection!.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = deleteSql;
        delete.Parameters.AddWithValue("$id", integrationId.ToString("D"));
        await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
