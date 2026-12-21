using System.Text.Json;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Store;

/// <summary>The migration guides last found in each GitHub repository, and when.</summary>
internal sealed class MigrationGuideStore(SqliteWorkspaceConnection connection)
{
    /// <summary>The guides last found in <paramref name="repository"/>, or null when it was never listed.</summary>
    public async Task<(DateTime ListedAt, IReadOnlyList<MigrationGuide> Guides)?> GetAsync(
        GitHubRepo repository, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT listed_at, guides FROM migration_guides WHERE repository = $repository;";
        command.Parameters.AddWithValue("$repository", Key(repository));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var guides = JsonSerializer.Deserialize<List<MigrationGuide>>(reader.GetString(1), StoreJson.Options) ?? [];
        return (SqliteTimestamp.Parse(reader.GetString(0)), guides);
    }

    public async Task SaveAsync(
        GitHubRepo repository, IReadOnlyList<MigrationGuide> guides, DateTime listedAt, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO migration_guides(repository, listed_at, guides) VALUES ($repository, $listed_at, $guides)
            ON CONFLICT(repository) DO UPDATE SET listed_at = excluded.listed_at, guides = excluded.guides;
            """;
        command.Parameters.AddWithValue("$repository", Key(repository));
        command.Parameters.AddWithValue("$listed_at", SqliteTimestamp.Format(listedAt));
        command.Parameters.AddWithValue("$guides", JsonSerializer.Serialize(guides, StoreJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Key(GitHubRepo repository) => repository.FullName.ToLowerInvariant();
}
