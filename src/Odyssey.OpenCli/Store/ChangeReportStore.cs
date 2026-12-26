using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Odyssey.OpenCli.Store;

/// <summary>The <c>change_reports</c> rows, keyed by <c>(ecosystem, identifier, from, to)</c>.</summary>
internal sealed class ChangeReportStore(SqliteWorkspaceConnection connection)
{
    /// <summary>
    /// Leaves out <c>severity</c>, which is stored for SQL queries only: the record reads it from the content.
    /// </summary>
    private const string SelectColumns = """
        SELECT r.integration_id, r.ecosystem, r.identifier, r.from_version, r.to_version,
               r.is_suppressed, r.freeze_note, r.generated_at, r.content,
               (SELECT json_group_array(s.url) FROM (
                   SELECT url FROM enrichment_sources
                   WHERE integration_id = r.integration_id AND type IN ('changelog', 'github-releases')
                   ORDER BY type, url) s)
        FROM change_reports r
        """;

    /// <summary>Every change report row, ordered by key.</summary>
    public async Task<IReadOnlyList<ChangeReportRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.change_report.list");

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = SelectColumns + " ORDER BY r.ecosystem, r.identifier, r.from_version, r.to_version;";
        return await ReadAllAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The change report rows for one integration, ordered by from and to version.</summary>
    public async Task<IReadOnlyList<ChangeReportRecord>> ListAsync(Guid integrationId, CancellationToken cancellationToken = default)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("store.change_report.list");
        activity?.SetTag("integration.id", integrationId.ToString());

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = SelectColumns + " WHERE r.integration_id = $integration_id ORDER BY r.from_version, r.to_version;";
        command.Parameters.AddWithValue("$integration_id", integrationId.ToString("D"));
        return await ReadAllAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Inserts each of <paramref name="records"/>, or replaces the row with the same key, and removes the
    /// <paramref name="retire"/> rows, in one transaction: a failure part-way leaves the rows as they were.
    /// Retirements run first, so a record may carry the key of a row being retired. Of two records with one key,
    /// the second wins.
    /// </summary>
    public async Task UpsertAsync(
        IReadOnlyCollection<ChangeReportRecord> records,
        IReadOnlyCollection<ChangeReportRecord> retire,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(retire);
        if (records.Count == 0 && retire.Count == 0)
        {
            return;
        }

        using var activity = OpenCliTelemetry.Source.StartActivity("store.change_report.upsert");
        activity?.SetTag("written", records.Count);
        activity?.SetTag("retired", retire.Count);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var row in retire)
        {
            await DeleteAsync(db, transaction, row, cancellationToken).ConfigureAwait(false);
        }

        foreach (var record in records)
        {
            await InsertAsync(db, transaction, record, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertAsync(
        SqliteConnection db, SqliteTransaction transaction, ChangeReportRecord record, CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO change_reports(ecosystem, identifier, integration_id, from_version, to_version, severity, is_suppressed, freeze_note, generated_at, content)
            VALUES ($ecosystem, $identifier, $integration_id, $from, $to, $severity, $suppressed, $note, $generated_at, $content)
            ON CONFLICT(ecosystem, identifier, from_version, to_version) DO UPDATE SET
                integration_id = excluded.integration_id,
                severity     = excluded.severity,
                is_suppressed = excluded.is_suppressed,
                freeze_note  = excluded.freeze_note,
                generated_at = excluded.generated_at,
                content      = excluded.content;
            """;
        command.Parameters.AddWithValue("$ecosystem", record.Ecosystem);
        command.Parameters.AddWithValue("$identifier", record.Identifier);
        command.Parameters.AddWithValue("$integration_id", (object?)record.IntegrationId?.ToString("D") ?? DBNull.Value);
        command.Parameters.AddWithValue("$from", record.FromVersion);
        command.Parameters.AddWithValue("$to", record.ToVersion);
        command.Parameters.AddWithValue("$severity", record.Severity);
        command.Parameters.AddWithValue("$suppressed", record.IsSuppressed ? 1 : 0);
        command.Parameters.AddWithValue("$note", record.FreezeNote);
        command.Parameters.AddWithValue("$generated_at", SqliteTimestamp.Format(record.GeneratedAt));
        command.Parameters.AddWithValue("$content", JsonSerializer.Serialize(record.Content, StoreJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task UpsertAsync(
        ChangeReportRecord record,
        IReadOnlyCollection<ChangeReportRecord> retire,
        CancellationToken cancellationToken = default) =>
        UpsertAsync([record], retire, cancellationToken);

    /// <summary>Removes the row with <paramref name="row"/>'s key. A missing row is not an error.</summary>
    public async Task DeleteAsync(ChangeReportRecord row, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(row);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.change_report.delete");
        activity?.SetTag("integration.id", row.IntegrationId?.ToString());

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await DeleteAsync(db, transaction: null, row, cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteAsync(
        SqliteConnection db, SqliteTransaction? transaction, ChangeReportRecord row, CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM change_reports
            WHERE ecosystem = $ecosystem AND identifier = $identifier AND from_version = $from AND to_version = $to;
            """;
        command.Parameters.AddWithValue("$ecosystem", row.Ecosystem);
        command.Parameters.AddWithValue("$identifier", row.Identifier);
        command.Parameters.AddWithValue("$from", row.FromVersion);
        command.Parameters.AddWithValue("$to", row.ToVersion);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<ChangeReportRecord>> ReadAllAsync(
        SqliteCommand command, CancellationToken cancellationToken)
    {
        var rows = new List<ChangeReportRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new ChangeReportRecord
            {
                IntegrationId = reader.IsDBNull(0) ? null : Guid.Parse(reader.GetString(0)),
                Ecosystem = reader.GetString(1),
                Identifier = reader.GetString(2),
                FromVersion = reader.GetString(3),
                ToVersion = reader.GetString(4),
                IsSuppressed = reader.GetInt64(5) != 0,
                FreezeNote = reader.GetString(6),
                GeneratedAt = SqliteTimestamp.Parse(reader.GetString(7)),
                Content = JsonSerializer.Deserialize<ChangeReportContent>(reader.GetString(8), StoreJson.Options)
                    ?? throw new InvalidOperationException("change_reports.content read back as null."),
                SourceUrls = JsonSerializer.Deserialize<string[]>(reader.GetString(9)) is { Length: > 0 } urls ? urls : [],
            });
        }

        return rows;
    }
}
