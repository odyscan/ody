using Microsoft.Data.Sqlite;

namespace Odyssey.OpenCli.Store;

internal sealed partial class SqliteLocalStore
{
    /// <inheritdoc />
    public async Task ReplaceOccurrencesAsync(
        Guid integrationId,
        IReadOnlyList<OccurrenceRecord> occurrences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(occurrences);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.occurrences.replace");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("count", occurrences.Count);

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await DeleteForIntegrationAsync(
            transaction, "DELETE FROM occurrences WHERE integration_id = $id;", integrationId, cancellationToken)
            .ConfigureAwait(false);

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO occurrences(integration_id, manifest_path, version_constraint, resolved_version, is_frozen, metadata)
                VALUES ($id, $manifest, $constraint, $resolved, $frozen, $metadata);
                """;
            insert.Parameters.AddWithValue("$id", integrationId.ToString("D"));
            var manifestParam = insert.Parameters.Add("$manifest", SqliteType.Text);
            var constraintParam = insert.Parameters.Add("$constraint", SqliteType.Text);
            var resolvedParam = insert.Parameters.Add("$resolved", SqliteType.Text);
            var frozenParam = insert.Parameters.Add("$frozen", SqliteType.Integer);
            var metadataParam = insert.Parameters.Add("$metadata", SqliteType.Text);

            await insert.ExecutePerRowAsync(occurrences, occurrence =>
            {
                manifestParam.Value = occurrence.ManifestPath;
                constraintParam.Value = (object?)occurrence.Constraint ?? DBNull.Value;
                resolvedParam.Value = (object?)occurrence.ResolvedVersion ?? DBNull.Value;
                frozenParam.Value = occurrence.IsFrozen ? 1 : 0;
                metadataParam.Value = MetadataParam(occurrence.Metadata);
            }, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OccurrenceRecord>> ListOccurrencesAsync(
        Guid integrationId,
        CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.occurrences.list");

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT manifest_path, version_constraint, resolved_version, is_frozen, metadata
            FROM occurrences
            WHERE integration_id = $id
            -- rowid keeps several occurrences of one manifest in the order they were written.
            ORDER BY manifest_path, rowid;
            """;
        command.Parameters.AddWithValue("$id", integrationId.ToString("D"));

        var results = new List<OccurrenceRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new OccurrenceRecord
            {
                IntegrationId = integrationId,
                ManifestPath = reader.GetString(0),
                Constraint = reader.IsDBNull(1) ? null : reader.GetString(1),
                ResolvedVersion = reader.IsDBNull(2) ? null : reader.GetString(2),
                IsFrozen = reader.GetInt64(3) != 0,
                Metadata = ReadMetadata(reader, 4),
            });
        }
        return results;
    }
}
