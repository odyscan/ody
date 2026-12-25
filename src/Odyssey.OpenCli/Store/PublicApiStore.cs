using System.Text.Json;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.OpenCli.Store;

/// <summary>The API comparisons already made, so the same two versions of a package are downloaded only once.</summary>
internal sealed class PublicApiStore(SqliteWorkspaceConnection connection)
{
    public async Task<PublicApiComparison?> GetAsync(
        InventoryEntry package, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            SELECT comparison FROM public_api_comparisons
            WHERE integration_id = $integration AND from_version = $from AND to_version = $to;
            """;
        command.Parameters.AddWithValue("$integration", package.Id.ToString("D"));
        command.Parameters.AddWithValue("$from", fromVersion);
        command.Parameters.AddWithValue("$to", toVersion);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string kept
            ? JsonSerializer.Deserialize<PublicApiComparison>(kept, StoreJson.Options)
            : null;
    }

    /// <summary>Keeps <paramref name="comparison"/> in place of the package's earlier ones, whose reports are gone.</summary>
    public async Task SaveAsync(
        InventoryEntry package, string fromVersion, string toVersion, PublicApiComparison comparison, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO public_api_comparisons(integration_id, from_version, to_version, comparison)
            VALUES ($integration, $from, $to, $comparison)
            ON CONFLICT(integration_id) DO UPDATE SET
                from_version = excluded.from_version, to_version = excluded.to_version, comparison = excluded.comparison;
            """;
        command.Parameters.AddWithValue("$integration", package.Id.ToString("D"));
        command.Parameters.AddWithValue("$from", fromVersion);
        command.Parameters.AddWithValue("$to", toVersion);
        command.Parameters.AddWithValue("$comparison", JsonSerializer.Serialize(comparison, StoreJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
