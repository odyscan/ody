using Microsoft.Data.Sqlite;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Store;

internal sealed partial class IntegrationVersionStore
{
    /// <summary>
    /// Adds versions and transitions to the integration's known version set in a single transaction,
    /// so a run never leaves a transition whose endpoints were not recorded. Upserting an existing
    /// version refreshes its release data but keeps a known date the new data lacks; an existing transition is
    /// left alone.
    /// </summary>
    public async Task PersistVersionsAndTransitionsAsync(
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(newTransitions);

        if (versions.Count == 0 && newTransitions.Count == 0)
        {
            return;
        }

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        if (versions.Count > 0)
        {
            await InsertVersionsAsync(db, transaction, integrationId, versions, cancellationToken)
                .ConfigureAwait(false);
        }

        if (newTransitions.Count > 0)
        {
            await InsertTransitionsAsync(db, transaction, integrationId, newTransitions, cancellationToken)
                .ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertVersionsAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        CancellationToken cancellationToken)
    {
        await using var insert = db.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO integration_versions(id, integration_id, version, released_at, release_notes, release_notes_kind, metadata, created_at)
            VALUES ($id, $integration_id, $version, $released_at, $release_notes, $release_notes_kind, $metadata, $created_at)
            ON CONFLICT(integration_id, version) DO UPDATE SET
                released_at        = COALESCE(excluded.released_at, integration_versions.released_at),
                release_notes      = excluded.release_notes,
                release_notes_kind = excluded.release_notes_kind,
                metadata           = excluded.metadata;
            """;
        insert.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        insert.Parameters.AddWithValue("$created_at", SqliteTimestamp.Format(DateTime.UtcNow));
        var idParam = insert.Parameters.Add("$id", SqliteType.Text);
        var versionParam = insert.Parameters.Add("$version", SqliteType.Text);
        var releasedAtParam = insert.Parameters.Add("$released_at", SqliteType.Text);
        var releaseNotesParam = insert.Parameters.Add("$release_notes", SqliteType.Text);
        var releaseNotesKindParam = insert.Parameters.Add("$release_notes_kind", SqliteType.Integer);
        var metadataParam = insert.Parameters.Add("$metadata", SqliteType.Text);

        await insert.ExecutePerRowAsync(versions, version =>
        {
            idParam.Value = version.Id.ToString("D");
            versionParam.Value = version.Version;
            releasedAtParam.Value = version.ReleasedAt is { } releasedAt ? SqliteTimestamp.Format(releasedAt) : DBNull.Value;
            releaseNotesParam.Value = (version.ReleaseNotes ?? string.Empty).Truncated(VersionBounds.MaxReleaseNotesLength);
            releaseNotesKindParam.Value = (int)version.ReleaseNotesKind;
            metadataParam.Value = (object?)version.Metadata ?? DBNull.Value;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertTransitionsAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        Guid integrationId,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken cancellationToken)
    {
        await using var insert = db.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO version_transitions(id, integration_id, from_version_id, to_version_id, has_breaking_changes, metadata)
            VALUES ($id, $integration_id, $from_version_id, $to_version_id, $has_breaking, $metadata)
            ON CONFLICT(integration_id, from_version_id, to_version_id) DO NOTHING;
            """;
        insert.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        var idParam = insert.Parameters.Add("$id", SqliteType.Text);
        var fromParam = insert.Parameters.Add("$from_version_id", SqliteType.Text);
        var toParam = insert.Parameters.Add("$to_version_id", SqliteType.Text);
        var breakingParam = insert.Parameters.Add("$has_breaking", SqliteType.Integer);
        var metadataParam = insert.Parameters.Add("$metadata", SqliteType.Text);

        await insert.ExecutePerRowAsync(newTransitions, transition =>
        {
            idParam.Value = transition.Id.ToString("D");
            fromParam.Value = transition.FromVersionId.ToString("D");
            toParam.Value = transition.ToVersionId.ToString("D");
            breakingParam.Value = transition.HasBreakingChanges ? 1 : 0;
            metadataParam.Value = (object?)transition.Metadata ?? DBNull.Value;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps an IN list under SQLite's bound-variable limit, which a package's whole version history can reach.
    /// </summary>
    private const int RestatementReadBatchSize = 500;

    /// <inheritdoc cref="IScanStore.ClaimVersionsAwaitingNotesAsync"/>
    /// <remarks>
    /// Prereleases are passed over in code, not SQL: only <see cref="VersionNormalizer.IsPrerelease"/> reads a
    /// version the way the scan does. The candidates are the rows of one retry window, so they stay few.
    /// </remarks>
    public async Task<IReadOnlyDictionary<string, NotesAwaitingRetry>> ClaimVersionsAwaitingNotesAsync(
        Guid integrationId, DateTime storedSince, EnrichmentKind kindBelow, bool includePrerelease, int limit,
        CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction =
            (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var claimed = (await ReadAwaitingNotesAsync(db, transaction, integrationId, storedSince, kindBelow, cancellationToken)
                .ConfigureAwait(false))
            .Where(row => includePrerelease || !VersionNormalizer.IsPrerelease(row.Version))
            .Take(limit)
            .ToDictionary(row => row.Version, row => row.Retry, StringComparer.Ordinal);

        await StampClaimedAsync(db, transaction, claimed.Values, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return claimed;
    }

    /// <summary>The rows awaiting notes, never-claimed first, then least recently claimed, oldest first within each.</summary>
    private static async Task<List<(string Version, NotesAwaitingRetry Retry)>> ReadAwaitingNotesAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        Guid integrationId,
        DateTime storedSince,
        EnrichmentKind kindBelow,
        CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        command.Parameters.AddWithValue("$stored_since", SqliteTimestamp.Format(storedSince));
        command.Parameters.AddWithValue("$kind_below", (int)kindBelow);

        command.CommandText = """
            SELECT id, version, release_notes = '', release_notes_kind, released_at
            FROM integration_versions
            WHERE integration_id = $integration_id
              AND (release_notes = '' OR release_notes_kind < $kind_below)
              AND created_at > $stored_since
            ORDER BY notes_claimed_at NULLS FIRST, created_at;
            """;

        var rows = new List<(string, NotesAwaitingRetry)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add((reader.GetString(1), new NotesAwaitingRetry(
                Guid.Parse(reader.GetString(0)),
                reader.GetBoolean(2) ? null : (EnrichmentKind)reader.GetInt32(3),
                reader.IsDBNull(4) ? null : SqliteTimestamp.Parse(reader.GetString(4)))));
        }

        return rows;
    }

    /// <summary>Stamps the claimed rows, so the next claim reaches the rest first.</summary>
    private static async Task StampClaimedAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        IEnumerable<NotesAwaitingRetry> claimed,
        CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE integration_versions SET notes_claimed_at = $now WHERE id = $id;";
        command.Parameters.AddWithValue("$now", SqliteTimestamp.Format(DateTime.UtcNow));
        var idParam = command.Parameters.Add("$id", SqliteType.Text);

        foreach (var row in claimed)
        {
            idParam.Value = row.VersionId.ToString("D");
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Merges partial metadata bags into versions already recorded, in their own transaction. The release
    /// date is left alone: a restatement changes what the registry says, not what was captured. Notes are
    /// written only over empty notes or notes of a lower kind. A merge that changes nothing writes nothing.
    /// </summary>
    public async Task ApplyRestatementsAsync(
        Guid integrationId,
        IReadOnlyList<VersionRestatement> restatements,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(restatements);

        if (restatements.Count == 0)
        {
            return;
        }

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction =
            (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await ApplyRestatementsAsync(db, transaction, integrationId, restatements, cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Merges each restatement's partial bag into the row's stored metadata, inside the caller's transaction, and
    /// writes only the rows that changed. Not through the upsert above: it replaces <c>release_notes</c> whole and
    /// would blank a version's notes.
    /// </summary>
    private async Task ApplyRestatementsAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        Guid integrationId,
        IReadOnlyList<VersionRestatement> restatements,
        CancellationToken cancellationToken)
    {
        var stored = await ReadMetadataByIdAsync(
            db, transaction, integrationId, restatements, cancellationToken).ConfigureAwait(false);

        await using var update = db.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE integration_versions SET metadata = $metadata WHERE id = $id;";
        var updateIdParam = update.Parameters.Add("$id", SqliteType.Text);
        var metadataParam = update.Parameters.Add("$metadata", SqliteType.Text);

        await using var fillNotes = db.CreateCommand();
        fillNotes.Transaction = transaction;
        fillNotes.CommandText = """
            UPDATE integration_versions SET release_notes = $notes, release_notes_kind = $kind
            WHERE id = $id AND (release_notes = '' OR release_notes_kind < $kind);
            """;
        var notesIdParam = fillNotes.Parameters.Add("$id", SqliteType.Text);
        var notesParam = fillNotes.Parameters.Add("$notes", SqliteType.Text);
        var notesKindParam = fillNotes.Parameters.Add("$kind", SqliteType.Integer);

        foreach (var restatement in restatements)
        {
            if (!stored.TryGetValue(restatement.VersionId, out var storedMetadata))
                continue;

            if (restatement.ReleaseNotes.Length > 0)
            {
                notesIdParam.Value = restatement.VersionId.ToString("D");
                notesParam.Value = restatement.ReleaseNotes.Truncated(VersionBounds.MaxReleaseNotesLength);
                notesKindParam.Value = (int)restatement.ReleaseNotesKind;
                await fillNotes.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            if (!MetadataBag.TryMerge(storedMetadata, restatement.Metadata, logger, out var merged))
                continue;

            updateIdParam.Value = restatement.VersionId.ToString("D");
            metadataParam.Value = merged;
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The stored bags of the rows the restatements name, read in batches.</summary>
    private static async Task<Dictionary<Guid, string?>> ReadMetadataByIdAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        Guid integrationId,
        IReadOnlyList<VersionRestatement> restatements,
        CancellationToken cancellationToken)
    {
        var stored = new Dictionary<Guid, string?>(restatements.Count);

        foreach (var batch in restatements.Chunk(RestatementReadBatchSize))
        {
            await using var read = db.CreateCommand();
            read.Transaction = transaction;

            var ids = batch.Select(r => r.VersionId.ToString("D")).ToList();
            var placeholders = read.BindInList("$id", ids);
            read.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
            read.CommandText = $"""
                SELECT id, metadata
                FROM integration_versions
                WHERE integration_id = $integration_id AND id IN ({placeholders});
                """;

            await using var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                stored[Guid.Parse(reader.GetString(0))] =
                    reader.IsDBNull(1) ? null : reader.GetString(1);
            }
        }

        return stored;
    }
}
