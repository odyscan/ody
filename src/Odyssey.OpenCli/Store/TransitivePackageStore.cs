using System.Text.Json;
using Microsoft.Data.Sqlite;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The <c>transitive_packages</c> and <c>locked_ecosystems</c> rows <c>discover</c> writes and <c>scan</c> reads.
/// Keyed by package, not integration id: a transitive package is never tracked.
/// </summary>
internal sealed class TransitivePackageStore(SqliteWorkspaceConnection connection)
{
    /// <summary>
    /// Replaces the transitive packages and locked ecosystems inside <paramref name="scope"/> with this
    /// discover's, in one transaction. Rows outside the scope are kept: a scoped run saw only its slice.
    /// So are the rows of <paramref name="failedLockEcosystems"/>: a lock that failed to read is no evidence
    /// its packages went away.
    /// </summary>
    public async Task ReplaceAsync(
        DiscoveryFilter scope,
        IReadOnlyList<TransitivePackageRecord> packages,
        IReadOnlyList<string> lockedEcosystems,
        IReadOnlyList<string> failedLockEcosystems,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(lockedEcosystems);
        ArgumentNullException.ThrowIfNull(failedLockEcosystems);
        using var activity = OpenCliTelemetry.Source.StartActivity("store.transitive.replace");
        activity?.SetTag("count", packages.Count);

        await using var db = await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        if (scope.IdentifierPatterns.Count == 0)
        {
            await DeleteReplacedAsync(db, transaction, "transitive_packages", scope, failedLockEcosystems, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            await DeleteGlobMatchesAsync(db, transaction, scope, failedLockEcosystems, cancellationToken).ConfigureAwait(false);
        }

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
            await insert.ExecutePerRowAsync(packages, package =>
            {
                (e.Value, i.Value, v.Value, feed.Value) = (package.Ecosystem, package.Identifier, package.Version, package.SourceFeedUrl);
                lockFiles.Value = JsonSerializer.Serialize(package.LockFiles, StoreJson.Options);
            }, cancellationToken).ConfigureAwait(false);
        }

        await DeleteReplacedAsync(db, transaction, "locked_ecosystems", scope,
            failedLockEcosystems, cancellationToken).ConfigureAwait(false);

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
        return await ReadRowsAsync(db, transaction: null, """
            SELECT ecosystem, identifier, version, lock_files, source_feed_url
            FROM transitive_packages
            ORDER BY ecosystem, identifier, version;
            """,
            reader => new TransitivePackageRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                JsonSerializer.Deserialize<List<string>>(reader.GetString(3), StoreJson.Options) ?? [],
                reader.GetString(4)),
            cancellationToken).ConfigureAwait(false);
    }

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
    /// Deletes the scope's ecosystems from <paramref name="table"/>, minus those whose lock failed to read, in one
    /// statement. Ecosystems match case-insensitively, as <see cref="DiscoveryFilter"/> matches them.
    /// </summary>
    private static async Task DeleteReplacedAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        string table,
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
        command.CommandText = $"DELETE FROM {table}{where};";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes the transitive packages a glob scope matches, minus those whose lock failed to read. SQL cannot apply
    /// the glob, so the rows are matched here by the rule the engine applied.
    /// </summary>
    private static async Task DeleteGlobMatchesAsync(
        SqliteConnection db,
        SqliteTransaction transaction,
        DiscoveryFilter scope,
        IReadOnlyList<string> failedLockEcosystems,
        CancellationToken cancellationToken)
    {
        var keys = await ReadRowsAsync(db, transaction, "SELECT ecosystem, identifier, version FROM transitive_packages;",
            reader => (Ecosystem: reader.GetString(0), Identifier: reader.GetString(1), Version: reader.GetString(2)),
            cancellationToken).ConfigureAwait(false);

        await using var delete = db.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM transitive_packages WHERE ecosystem = $e AND identifier = $i AND version = $v;";
        var e = delete.Parameters.Add("$e", SqliteType.Text);
        var i = delete.Parameters.Add("$i", SqliteType.Text);
        var v = delete.Parameters.Add("$v", SqliteType.Text);
        foreach (var key in keys)
        {
            if (scope.Matches(key.Ecosystem, key.Identifier)
                && !failedLockEcosystems.Contains(key.Ecosystem, StringComparer.OrdinalIgnoreCase))
            {
                (e.Value, i.Value, v.Value) = key;
                await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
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
        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(map(reader));
        }
        return rows;
    }
}
