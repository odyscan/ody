using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The known version set of each integration and the transitions between its versions, stored as the
/// pipeline's own <see cref="IntegrationVersion"/> and <see cref="VersionTransition"/> records.
/// </summary>
internal sealed partial class IntegrationVersionStore(
    SqliteWorkspaceConnection connection, ILogger<IntegrationVersionStore> logger)
{
    /// <summary>
    /// Returns the id of the integration's row for <paramref name="version"/>, inserting a bare row when
    /// none exists. The same version must get the same id on the next run, so its transition deduplicates.
    /// </summary>
    public async Task<Guid> GetOrCreateVersionIdAsync(
        Guid integrationId, string version, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var newId = Guid.CreateVersion7();
        await using (var insert = db.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO integration_versions(id, integration_id, version, released_at, release_notes, metadata, created_at)
                VALUES ($id, $integration_id, $version, NULL, '', NULL, $created_at)
                ON CONFLICT(integration_id, version) DO NOTHING
                RETURNING id;
                """;
            insert.Parameters.AddWithValue("$id", newId.ToString("D"));
            insert.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
            insert.Parameters.AddWithValue("$version", version);
            var now = SqliteTimestamp.Format(DateTime.UtcNow);
            insert.Parameters.AddWithValue("$created_at", now);

            if (await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string insertedId)
            {
                return Guid.Parse(insertedId);
            }
        }

        await using (var select = db.CreateCommand())
        {
            select.CommandText = """
                SELECT id FROM integration_versions
                WHERE integration_id = $integration_id AND version = $version
                LIMIT 1;
                """;
            select.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
            select.Parameters.AddWithValue("$version", version);

            return (await select.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) is string existing
                ? Guid.Parse(existing)
                : throw new InvalidOperationException(
                    $"integration_versions row for integration {integrationId} version '{version}' disappeared between INSERT and SELECT.");
        }
    }

    /// <inheritdoc cref="IScanStore.GetExistingVersionsAsync"/>
    public async Task<IReadOnlyDictionary<string, IntegrationVersion>> GetExistingVersionsAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versionStrings);

        var result = new Dictionary<string, IntegrationVersion>(StringComparer.Ordinal);
        if (versionStrings.Count == 0)
        {
            return result;
        }

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();

        var placeholders = command.BindInList("$v", versionStrings);
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        command.CommandText = $"""
            SELECT id, version, released_at, release_notes, metadata, release_notes_kind
            FROM integration_versions
            WHERE integration_id = $integration_id AND version IN ({placeholders});
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var version = ReadVersion(reader);
            result[version.Version] = version;
        }

        return result;
    }

    /// <inheritdoc cref="IScanStore.GetVersionStringsAsync"/>
    public async Task<IReadOnlyList<string>> GetVersionStringsAsync(
        Guid integrationId, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();

        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        command.CommandText = """
            SELECT version
            FROM integration_versions
            WHERE integration_id = $integration_id;
            """;

        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    /// <inheritdoc cref="IScanStore.GetVersionMetadataAsync"/>
    public async Task<IReadOnlyDictionary<string, StoredVersionMetadata>> GetVersionMetadataAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versionStrings);

        var result = new Dictionary<string, StoredVersionMetadata>(StringComparer.Ordinal);
        if (versionStrings.Count == 0)
        {
            return result;
        }

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();

        var placeholders = command.BindInList("$v", versionStrings);
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));

        command.CommandText = $"""
            SELECT id, version, metadata
            FROM integration_versions
            WHERE integration_id = $integration_id AND version IN ({placeholders});
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var version = reader.GetString(1);
            var metadata = reader.IsDBNull(2) ? null : reader.GetString(2);
            result[version] = new StoredVersionMetadata(
                Guid.Parse(reader.GetString(0)), version, MetadataBag.TryParse(metadata, logger));
        }

        return result;
    }

    /// <summary>
    /// The stored metadata of the integration's row for <paramref name="version"/>, matched ignoring case, or
    /// null when the version has no row or no metadata. Of two spellings, the exact one wins.
    /// </summary>
    public async Task<JsonObject?> GetMetadataIgnoringCaseAsync(
        Guid integrationId, string version, CancellationToken cancellationToken = default)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        command.Parameters.AddWithValue("$version", version);
        command.CommandText = """
            SELECT metadata
            FROM integration_versions
            WHERE integration_id = $integration_id AND version = $version COLLATE NOCASE
            ORDER BY version = $version DESC
            LIMIT 1;
            """;

        var metadata = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        return MetadataBag.TryParse(metadata, NullLogger.Instance);
    }

    /// <inheritdoc cref="IScanStore.GetExistingTransitionsAsync"/>
    public async Task<IReadOnlyList<VersionTransition>> GetExistingTransitionsAsync(
        Guid integrationId, IReadOnlySet<Guid> toVersionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toVersionIds);

        var result = new List<VersionTransition>();
        if (toVersionIds.Count == 0)
        {
            return result;
        }

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();

        var placeholders = command.BindInList("$t", toVersionIds);
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        command.CommandText = $"""
            SELECT id, from_version_id, to_version_id, has_breaking_changes, metadata
            FROM version_transitions
            WHERE integration_id = $integration_id AND to_version_id IN ({placeholders});
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new VersionTransition
            {
                Id = Guid.Parse(reader.GetString(0)),
                FromVersionId = Guid.Parse(reader.GetString(1)),
                ToVersionId = Guid.Parse(reader.GetString(2)),
                HasBreakingChanges = reader.GetInt64(3) != 0,
                Metadata = reader.IsDBNull(4) ? null : reader.GetString(4),
            });
        }

        return result;
    }

    /// <inheritdoc cref="IScanStore.GetVersionByIdAsync"/>
    public async Task<IntegrationVersion?> GetVersionByIdAsync(Guid versionId, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            SELECT id, version, released_at, release_notes, metadata, release_notes_kind
            FROM integration_versions
            WHERE id = $id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", versionId.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadVersion(reader) : null;
    }

    private static IntegrationVersion ReadVersion(SqliteDataReader reader) =>
        new(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : SqliteTimestamp.Parse(reader.GetString(2)),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4))
        {
            ReleaseNotesKind = (EnrichmentKind)reader.GetInt32(5),
        };
}
