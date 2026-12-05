using System.Text.Json;
using Microsoft.Data.Sqlite;
using Odyssey.Abstractions.Advisories;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// Stored security advisories, keyed by <c>(ecosystem, identifier, version)</c> rather than integration id,
/// so they outlive any one inventory row.
/// </summary>
internal sealed class AdvisoryStore(SqliteWorkspaceConnection connection)
{
    /// <summary>
    /// Records one advisory pass at <paramref name="checkedAt"/>: moves the pass marker and upserts one row
    /// per checked package version, clean ones included, in one transaction. Pass only completed lookups, so
    /// a failed check keeps its old row. The marker moves even for an empty set, so every row this pass did not
    /// write reads back as stale.
    /// </summary>
    public async Task UpsertSetsAsync(
        IReadOnlyList<AdvisorySetRecord> sets,
        DateTime checkedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sets);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.advisory.upsert");
        activity?.SetTag("count", sets.Count);

        var stamp = SqliteTimestamp.Format(checkedAt);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var marker = db.CreateCommand())
        {
            marker.Transaction = transaction;
            marker.CommandText = """
                INSERT INTO advisory_pass(id, last_pass_at) VALUES (1, $checked_at)
                ON CONFLICT(id) DO UPDATE SET last_pass_at = excluded.last_pass_at;
                """;
            marker.Parameters.AddWithValue("$checked_at", stamp);
            await marker.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var upsert = db.CreateCommand())
        {
            upsert.Transaction = transaction;
            upsert.CommandText = """
                INSERT INTO version_advisories(ecosystem, identifier, version, checked_at, advisories)
                VALUES ($ecosystem, $identifier, $version, $checked_at, $advisories)
                ON CONFLICT(ecosystem, identifier, version) DO UPDATE SET
                    checked_at = excluded.checked_at,
                    advisories = excluded.advisories;
                """;
            var ecosystemParam = upsert.Parameters.Add("$ecosystem", SqliteType.Text);
            var identifierParam = upsert.Parameters.Add("$identifier", SqliteType.Text);
            var versionParam = upsert.Parameters.Add("$version", SqliteType.Text);
            upsert.Parameters.AddWithValue("$checked_at", stamp);
            var advisoriesParam = upsert.Parameters.Add("$advisories", SqliteType.Text);

            await upsert.ExecutePerRowAsync(sets, set =>
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(set.Ecosystem);
                ArgumentException.ThrowIfNullOrWhiteSpace(set.Identifier);
                ArgumentException.ThrowIfNullOrWhiteSpace(set.Version);
                ArgumentNullException.ThrowIfNull(set.Advisories);

                ecosystemParam.Value = set.Ecosystem;
                identifierParam.Value = set.Identifier;
                versionParam.Value = set.Version;
                advisoriesParam.Value = JsonSerializer.Serialize(set.Advisories, StoreJson.Options);
            }, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the stored advisory state for a package version, or <c>null</c> when it was never checked.
    /// </summary>
    public async Task<StoredAdvisorySet?> GetSetAsync(
        string ecosystem,
        string identifier,
        string version,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ecosystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.advisory.get");
        activity?.SetTag("ecosystem", ecosystem);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            SELECT checked_at,
                   advisories,
                   (SELECT last_pass_at FROM advisory_pass WHERE id = 1) AS last_pass_at
            FROM version_advisories
            WHERE ecosystem = $ecosystem AND identifier = $identifier AND version = $version
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$ecosystem", ecosystem);
        command.Parameters.AddWithValue("$identifier", identifier);
        command.Parameters.AddWithValue("$version", version);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var checkedAt = SqliteTimestamp.Parse(reader.GetString(0));
        var json = reader.IsDBNull(1) ? "[]" : reader.GetString(1);
        var advisories = JsonSerializer.Deserialize<List<SecurityAdvisory>>(json, StoreJson.Options) ?? [];
        var lastPassAt = reader.IsDBNull(2) ? (DateTime?)null : SqliteTimestamp.Parse(reader.GetString(2));
        var stale = lastPassAt is { } horizon && checkedAt < horizon;
        return new StoredAdvisorySet(checkedAt, advisories, stale);
    }
}
