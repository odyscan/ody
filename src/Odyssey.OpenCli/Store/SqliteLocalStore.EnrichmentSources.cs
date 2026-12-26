using Microsoft.Data.Sqlite;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Store;

internal sealed partial class SqliteLocalStore
{
    /// <inheritdoc />
    public async Task SaveEnrichmentSourcesAsync(
        Guid integrationId,
        IReadOnlyList<DiscoveredEnrichmentSource> sources,
        DateTime discoveredAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.enrichment_sources.save");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("count", sources.Count);

        var stamp = SqliteTimestamp.Format(discoveredAt);

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await DeleteForIntegrationAsync(
            transaction, "DELETE FROM enrichment_sources WHERE integration_id = $id;", integrationId, cancellationToken)
            .ConfigureAwait(false);

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO enrichment_sources(integration_id, type, url, name, description, is_verified, first_version, end_version)
                VALUES ($id, $type, $url, $name, $description, $verified, $firstVersion, $endVersion)
                ON CONFLICT(integration_id, url) DO UPDATE SET
                    type          = excluded.type,
                    name          = excluded.name,
                    description   = excluded.description,
                    is_verified   = excluded.is_verified,
                    first_version = excluded.first_version,
                    end_version   = excluded.end_version;
                """;
            insert.Parameters.AddWithValue("$id", integrationId.ToString("D"));
            var typeParam = insert.Parameters.Add("$type", SqliteType.Text);
            var urlParam = insert.Parameters.Add("$url", SqliteType.Text);
            var nameParam = insert.Parameters.Add("$name", SqliteType.Text);
            var descriptionParam = insert.Parameters.Add("$description", SqliteType.Text);
            var verifiedParam = insert.Parameters.Add("$verified", SqliteType.Integer);
            var firstVersionParam = insert.Parameters.Add("$firstVersion", SqliteType.Text);
            var endVersionParam = insert.Parameters.Add("$endVersion", SqliteType.Text);

            await insert.ExecutePerRowAsync(sources, source =>
            {
                typeParam.Value = source.Type.Word;
                urlParam.Value = source.Url;
                nameParam.Value = source.Name;
                descriptionParam.Value = source.Description;
                verifiedParam.Value = source.IsVerified ? 1 : 0;
                firstVersionParam.Value = (object?)source.FirstVersion ?? DBNull.Value;
                endVersionParam.Value = (object?)source.EndVersion ?? DBNull.Value;
            }, cancellationToken).ConfigureAwait(false);
        }

        await using (var stampCommand = connection.CreateCommand())
        {
            stampCommand.Transaction = transaction;
            stampCommand.CommandText =
                "UPDATE integrations SET enrichment_sources_discovered_at = $stamp WHERE id = $id;";
            stampCommand.Parameters.AddWithValue("$stamp", stamp);
            stampCommand.Parameters.AddWithValue("$id", integrationId.ToString("D"));
            await stampCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task MarkNoEnrichmentSourcesFoundAsync(
        Guid integrationId,
        DateTime lookedUpAt,
        CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.enrichment_sources.mark_none");
        activity?.SetTag("integration.id", integrationId.ToString());

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE integrations SET enrichment_sources_discovered_at = $stamp
            WHERE id = $id
              AND NOT EXISTS (SELECT 1 FROM enrichment_sources WHERE integration_id = $id);
            """;
        command.Parameters.AddWithValue("$stamp", SqliteTimestamp.Format(lookedUpAt));
        command.Parameters.AddWithValue("$id", integrationId.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiscoveredEnrichmentSource>> ListEnrichmentSourcesAsync(
        Guid integrationId,
        CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.enrichment_sources.list");

        await using var connection = await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT type, url, name, description, is_verified, first_version, end_version
            FROM enrichment_sources
            WHERE integration_id = $id
            ORDER BY url;
            """;
        command.Parameters.AddWithValue("$id", integrationId.ToString("D"));

        var results = new List<DiscoveredEnrichmentSource>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (ScanSourceType.FromWord(reader.GetString(0)) is not { } type)
            {
                continue;
            }

            results.Add(new DiscoveredEnrichmentSource(
                Type: type,
                Url: reader.GetString(1),
                Name: reader.GetString(2),
                Description: reader.GetString(3),
                IsVerified: reader.GetInt64(4) != 0)
            {
                FirstVersion = reader.IsDBNull(5) ? null : reader.GetString(5),
                EndVersion = reader.IsDBNull(6) ? null : reader.GetString(6),
            });
        }
        return results;
    }
}
