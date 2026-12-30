using System.Text.Json;
using Microsoft.Data.Sqlite;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The <c>transitive_packages</c> and <c>locked_ecosystems</c> rows <c>discover</c> writes and <c>scan</c> reads.
/// Keyed by package, not integration id: a transitive package is never tracked.
/// </summary>
internal sealed class TransitivePackageStore(SqliteWorkspaceConnection connection, Ecosystems ecosystems)
{
    private const string SelectPackages =
        "SELECT ecosystem, identifier, version, lock_files, source_feed_url FROM transitive_packages";

    /// <summary>
    /// Replaces the transitive packages and locked ecosystems inside <paramref name="scope"/> with this
    /// discover's, in one transaction. Rows outside the scope are kept: a scoped run saw only its slice.
    /// So are the versions a file in <paramref name="unread"/> may still name.
    /// </summary>
    public async Task ReplaceAsync(
        DiscoveryFilter scope,
        IReadOnlyList<TransitivePackageRecord> packages,
        IReadOnlyList<string> lockedEcosystems,
        UnreadSources unread,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(lockedEcosystems);
        ArgumentNullException.ThrowIfNull(unread);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.transitive.replace");
        activity?.SetTag("count", packages.Count);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var stored = await ReadPackagesAsync(db, transaction, cancellationToken).ConfigureAwait(false);
        var replaced = stored.Where(p => scope.Matches(p.Ecosystem, p.Identifier)).ToList();
        await DeleteAsync(db, transaction, replaced, cancellationToken).ConfigureAwait(false);

        await using (var insert = db.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO transitive_packages(ecosystem, identifier, version, lock_files, source_feed_url)
                VALUES ($e, $i, $v, $lock_files, $feed)
                ON CONFLICT(ecosystem, identifier, version) DO UPDATE SET
                    lock_files = excluded.lock_files,
                    source_feed_url = excluded.source_feed_url;
                """;
            var e = insert.Parameters.Add("$e", SqliteType.Text);
            var i = insert.Parameters.Add("$i", SqliteType.Text);
            var v = insert.Parameters.Add("$v", SqliteType.Text);
            var lockFiles = insert.Parameters.Add("$lock_files", SqliteType.Text);
            var feed = insert.Parameters.Add("$feed", SqliteType.Text);
            await insert.ExecutePerRowAsync(MergeUnread(packages, replaced, unread), package =>
            {
                (e.Value, i.Value, v.Value, feed.Value) = (package.Ecosystem, package.Identifier, package.Version, package.SourceFeedUrl);
                lockFiles.Value = JsonSerializer.Serialize(package.Files, StoreJson.Options);
            }, cancellationToken).ConfigureAwait(false);
        }

        await DeleteLockedEcosystemsAsync(db, transaction, scope,
            unread.LockEcosystems, cancellationToken).ConfigureAwait(false);

        await using (var insert = db.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO locked_ecosystems(ecosystem) VALUES ($e) ON CONFLICT(ecosystem) DO NOTHING;";
            var e = insert.Parameters.Add("$e", SqliteType.Text);
            await insert.ExecutePerRowAsync(lockedEcosystems, ecosystem => e.Value = ecosystem, cancellationToken)
                .ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Every transitive package, ordered by ecosystem, identifier and version.</summary>
    public async Task<IReadOnlyList<TransitivePackageRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadPackagesAsync(db, transaction: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The stored versions of one package, whatever the letter case of its name.</summary>
    public async Task<IReadOnlyList<TransitivePackageRecord>> ListAsync(
        string ecosystem, string identifier, CancellationToken cancellationToken = default)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = db.CreateCommand();
        command.CommandText = SelectPackages
            + " WHERE ecosystem = $ecosystem AND identifier = $identifier COLLATE NOCASE ORDER BY version;";
        command.Parameters.AddWithValue("$ecosystem", ecosystem);
        command.Parameters.AddWithValue("$identifier", identifier);
        return await ReadRowsAsync(command, ToPackage, cancellationToken).ConfigureAwait(false);
    }

    private static Task<IReadOnlyList<TransitivePackageRecord>> ReadPackagesAsync(
        SqliteConnection db, SqliteTransaction? transaction, CancellationToken cancellationToken) =>
        ReadRowsAsync(
            db, transaction, SelectPackages + " ORDER BY ecosystem, identifier, version;", ToPackage, cancellationToken);

    private static TransitivePackageRecord ToPackage(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        JsonSerializer.Deserialize<List<string>>(reader.GetString(3), StoreJson.Options) ?? [],
        reader.GetString(4));

    /// <summary>
    /// The ecosystems the last discover found a lock file for, ordered; any other has its transitive packages unknown.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListLockedEcosystemsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadRowsAsync(db, transaction: null, "SELECT ecosystem FROM locked_ecosystems ORDER BY ecosystem;",
            reader => reader.GetString(0), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes the scope's locked ecosystems, minus those whose lock failed to read, in one statement. Ecosystems
    /// match case-insensitively, as <see cref="DiscoveryFilter"/> matches them.
    /// </summary>
    private static async Task DeleteLockedEcosystemsAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        DiscoveryFilter scope,
        IReadOnlyList<string> failedLockEcosystems,
        CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        var conditions = new List<string>();
        if (scope.Ecosystems.Count > 0)
        {
            conditions.Add($"ecosystem COLLATE NOCASE IN ({command.BindInList("$in", [.. scope.Ecosystems])})");
        }
        if (failedLockEcosystems.Count > 0)
        {
            conditions.Add($"ecosystem COLLATE NOCASE NOT IN ({command.BindInList("$out", [.. failedLockEcosystems])})");
        }
        var where = conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : string.Empty;
        command.CommandText = $"DELETE FROM locked_ecosystems{where};";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The packages to store: those found, and the replaced ones an unread file may still name. When any of them
    /// has a private feed, every version of that package gets it, so its name is never sent to OSV.
    /// </summary>
    private List<TransitivePackageRecord> MergeUnread(
        IReadOnlyList<TransitivePackageRecord> found, IReadOnlyList<TransitivePackageRecord> replaced, UnreadSources unread)
    {
        var keyComparer = TransitivePackages.KeyComparer(ecosystems.IdentifierComparer);
        var keptKeys = unread.MergeStored([], [.. replaced.Select(WithoutFeed)], ecosystems.IdentifierComparer)
            .Select(p => (p.Ecosystem, p.Identifier, p.Version))
            .ToHashSet(keyComparer);
        var sources = found
            .Concat(replaced.Where(p => keptKeys.Contains((p.Ecosystem, p.Identifier, p.Version))))
            .ToList();
        var feeds = sources
            .GroupBy(p => (p.Ecosystem, p.Identifier, p.Version), keyComparer)
            .ToDictionary(same => same.Key, same => same.First().SourceFeedUrl, keyComparer);
        var privateFeeds = sources
            .Where(p => !ecosystems.IsPublicFeed(p.Ecosystem, p.SourceFeedUrl))
            .GroupBy(p => (p.Ecosystem, p.Identifier, string.Empty), keyComparer)
            .ToDictionary(same => same.Key, same => same.First().SourceFeedUrl, keyComparer);

        return
        [
            .. unread.MergeStored([.. found.Select(WithoutFeed)], [.. replaced.Select(WithoutFeed)], ecosystems.IdentifierComparer)
                .Select(p => new TransitivePackageRecord(
                    p.Ecosystem,
                    p.Identifier,
                    p.Version,
                    p.Files,
                    privateFeeds.GetValueOrDefault((p.Ecosystem, p.Identifier, string.Empty))
                        ?? feeds[(p.Ecosystem, p.Identifier, p.Version)])),
        ];

        static TransitivePackage WithoutFeed(TransitivePackageRecord p) => new(p.Ecosystem, p.Identifier, p.Version, p.Files);
    }

    private static async Task DeleteAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        IReadOnlyList<TransitivePackageRecord> packages,
        CancellationToken cancellationToken)
    {
        await using var delete = db.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM transitive_packages WHERE ecosystem = $e AND identifier = $i AND version = $v;";
        var e = delete.Parameters.Add("$e", SqliteType.Text);
        var i = delete.Parameters.Add("$i", SqliteType.Text);
        var v = delete.Parameters.Add("$v", SqliteType.Text);
        await delete.ExecutePerRowAsync(
            packages,
            package => (e.Value, i.Value, v.Value) = (package.Ecosystem, package.Identifier, package.Version),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<T>> ReadRowsAsync<T>(
        SqliteConnection db,
        SqliteTransaction? transaction,
        string sql,
        Func<SqliteDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return await ReadRowsAsync(command, map, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<T>> ReadRowsAsync<T>(
        SqliteCommand command, Func<SqliteDataReader, T> map, CancellationToken cancellationToken)
    {
        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(map(reader));
        }
        return rows;
    }
}
