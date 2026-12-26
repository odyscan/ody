using System.Text.Json;
using Odyssey.Abstractions;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Store;

/// <summary>The migration guides last found in each GitHub repository, and when.</summary>
internal sealed class MigrationGuideStore(SqliteWorkspaceConnection connection)
{
    /// <summary>The guides last found in <paramref name="repository"/>, or null when it was never listed.</summary>
    public async Task<KeptMigrationGuides?> GetAsync(GitHubRepo repository, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT listed_at, listing FROM repository_guides WHERE repository = $repository;";
        command.Parameters.AddWithValue("$repository", Key(repository));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var listing = JsonSerializer.Deserialize<MigrationGuideListing>(reader.GetString(1), StoreJson.Options)!;
        return new KeptMigrationGuides(SqliteTimestamp.Parse(reader.GetString(0)), listing);
    }

    public async Task SaveAsync(GitHubRepo repository, KeptMigrationGuides guides, CancellationToken cancellationToken)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO repository_guides(repository, listed_at, listing) VALUES ($repository, $listed_at, $listing)
            ON CONFLICT(repository) DO UPDATE SET listed_at = excluded.listed_at, listing = excluded.listing;
            """;
        command.Parameters.AddWithValue("$repository", Key(repository));
        command.Parameters.AddWithValue("$listed_at", SqliteTimestamp.Format(guides.ListedAt));
        command.Parameters.AddWithValue("$listing", JsonSerializer.Serialize(guides.Listing, StoreJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Key(GitHubRepo repository) => repository.FullName.ToLowerInvariant();
}
