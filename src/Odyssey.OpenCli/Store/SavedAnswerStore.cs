using System.Text.Json;
using Microsoft.Data.Sqlite;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Store;

/// <summary>Saved answers in the workspace database, one per version of an integration.</summary>
internal sealed class SavedAnswerStore(SqliteWorkspaceConnection connection) : ISavedAnswerStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, SavedAnswer>> GetAsync(
        Guid integrationId, string askedOf, DateTime savedSince, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            SELECT answer FROM saved_answers
            WHERE integration_id = $integration AND asked_of = $asked_of AND saved_at > $since;
            """;
        command.Parameters.AddWithValue("$integration", integrationId.ToString("D"));
        command.Parameters.AddWithValue("$asked_of", askedOf);
        command.Parameters.AddWithValue("$since", SqliteTimestamp.Format(savedSince));

        var answers = new Dictionary<string, SavedAnswer>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var answer = JsonSerializer.Deserialize<SavedAnswer>(reader.GetString(0), StoreJson.Options)!;
            answers.Add(answer.Version, answer);
        }

        return answers;
    }

    /// <inheritdoc />
    public async Task SaveAsync(
        Guid integrationId,
        string askedOf,
        DateTime savedAt,
        DateTime dropUntil,
        IReadOnlyList<SavedAnswer> answers,
        CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await DeleteUnusableAsync(transaction, integrationId, askedOf, dropUntil, cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO saved_answers(integration_id, version, asked_of, saved_at, answer)
            VALUES ($integration, $version, $asked_of, $saved_at, $answer)
            ON CONFLICT(integration_id, version) DO UPDATE SET
                asked_of = excluded.asked_of, saved_at = excluded.saved_at, answer = excluded.answer;
            """;
        command.Parameters.AddWithValue("$integration", integrationId.ToString("D"));
        command.Parameters.AddWithValue("$asked_of", askedOf);
        command.Parameters.AddWithValue("$saved_at", SqliteTimestamp.Format(savedAt));
        var version = command.Parameters.Add("$version", SqliteType.Text);
        var json = command.Parameters.Add("$answer", SqliteType.Text);

        await command.ExecutePerRowAsync(answers, answer =>
        {
            version.Value = answer.Version;
            json.Value = JsonSerializer.Serialize(answer, StoreJson.Options);
        }, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteUnusableAsync(
        SqliteTransaction transaction, Guid integrationId, string askedOf, DateTime dropUntil, CancellationToken cancellationToken)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM saved_answers
            WHERE integration_id = $integration AND (asked_of <> $asked_of OR saved_at <= $until);
            """;
        command.Parameters.AddWithValue("$integration", integrationId.ToString("D"));
        command.Parameters.AddWithValue("$asked_of", askedOf);
        command.Parameters.AddWithValue("$until", SqliteTimestamp.Format(dropUntil));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
