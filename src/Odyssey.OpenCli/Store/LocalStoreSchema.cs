using Microsoft.Data.Sqlite;
using Odyssey.NuGet;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The workspace database's tables and its upgrade rule. A database at any other version is reset, so no
/// store may assume a row survives a version change.
/// </summary>
internal static class LocalStoreSchema
{
    /// <summary>
    /// Bumped whenever any table's shape changes. Any other version, older or newer, has every data table
    /// dropped and rebuilt, so a bump costs a re-discover and a re-scan rather than a migration.
    /// </summary>
    public const int CurrentSchemaVersion = 2;

    private const string Tables = """
        CREATE TABLE IF NOT EXISTS integrations (
            id                               TEXT NOT NULL PRIMARY KEY,
            ecosystem                        TEXT NOT NULL,
            identifier                       TEXT NOT NULL,
            resolved_version                 TEXT NULL,
            discovered_at                    TEXT NOT NULL,
            updated_at                       TEXT NOT NULL,
            is_tracked                       INTEGER NOT NULL DEFAULT 1,
            metadata                         TEXT NULL,
            enrichment_sources_discovered_at TEXT NULL,
            source_feed_url                  TEXT NOT NULL DEFAULT '',
            UNIQUE(ecosystem, identifier)
        );

        -- No unique key: one manifest can declare an integration more than once (conditional
        -- PackageReferences at different versions). Callers de-duplicate before writing.
        CREATE TABLE IF NOT EXISTS occurrences (
            integration_id     TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            manifest_path      TEXT NOT NULL,
            version_constraint TEXT NULL,
            resolved_version   TEXT NULL,
            is_frozen          INTEGER NOT NULL DEFAULT 0,
            metadata           TEXT NULL
        );

        CREATE INDEX IF NOT EXISTS idx_occurrences_integration ON occurrences(integration_id);

        -- integrations.enrichment_sources_discovered_at records when these rows were resolved.
        CREATE TABLE IF NOT EXISTS enrichment_sources (
            integration_id  TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            type            TEXT NOT NULL,
            url             TEXT NOT NULL,
            name            TEXT NOT NULL DEFAULT '',
            description     TEXT NOT NULL DEFAULT '',
            is_verified     INTEGER NOT NULL DEFAULT 0,
            -- The oldest version the source applies to; NULL for every version.
            first_version   TEXT NULL,
            -- The version from which another repository applies instead; NULL when the source still does.
            end_version     TEXT NULL,
            PRIMARY KEY (integration_id, url)
        );

        -- The known version set and its transitions. A version already here is not reported again.
        CREATE TABLE IF NOT EXISTS integration_versions (
            id              TEXT NOT NULL PRIMARY KEY,
            integration_id  TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            version         TEXT NOT NULL,
            -- Null when the registry gave no date.
            released_at     TEXT NULL,
            release_notes   TEXT NOT NULL DEFAULT '',
            -- The EnrichmentKind the notes came from, so weaker notes can be upgraded.
            release_notes_kind INTEGER NOT NULL DEFAULT 0,
            metadata        TEXT NULL,
            -- When the row was first stored: empty notes are retried for a week after it.
            created_at      TEXT NOT NULL,
            -- When a scan last retried the empty notes, so the next one starts with the rest.
            notes_claimed_at TEXT NULL,
            UNIQUE(integration_id, version)
        );

        CREATE TABLE IF NOT EXISTS version_transitions (
            id                   TEXT NOT NULL PRIMARY KEY,
            integration_id       TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            from_version_id      TEXT NOT NULL,
            to_version_id        TEXT NOT NULL,
            has_breaking_changes INTEGER NOT NULL DEFAULT 0,
            metadata             TEXT NULL,
            UNIQUE(integration_id, from_version_id, to_version_id)
        );

        -- Keyed by package version, not integration, so transitive packages share it. A row means
        -- "checked"; advisories = '[]' is checked and clean, unlike a missing row.
        CREATE TABLE IF NOT EXISTS version_advisories (
            ecosystem  TEXT NOT NULL,
            identifier TEXT NOT NULL,
            version    TEXT NOT NULL,
            checked_at TEXT NOT NULL,
            advisories TEXT NOT NULL DEFAULT '[]',
            PRIMARY KEY (ecosystem, identifier, version)
        );

        -- The pairs the last discover's lock files resolved, or its manifests declared, that no integration
        -- covers: checked for advisories by scan, never tracked. lock_files is a JSON array of the
        -- repository-relative paths that name the pair, manifests included.
        CREATE TABLE IF NOT EXISTS transitive_packages (
            ecosystem       TEXT NOT NULL,
            identifier      TEXT NOT NULL,
            version         TEXT NOT NULL,
            lock_files      TEXT NOT NULL DEFAULT '[]',
            source_feed_url TEXT NOT NULL DEFAULT '',
            PRIMARY KEY (ecosystem, identifier, version)
        );

        -- The ecosystems the last discover found a lock file for. Any other ecosystem's transitive
        -- packages are unknown, which scan reports as not vuln-checked rather than as clean.
        CREATE TABLE IF NOT EXISTS locked_ecosystems (
            ecosystem TEXT NOT NULL PRIMARY KEY
        );

        -- When the last advisory pass ran, even one that refreshed nothing. A version_advisories row
        -- checked before it is stale, so an outage reports not-checked instead of an old finding.
        CREATE TABLE IF NOT EXISTS advisory_pass (
            id           INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
            last_pass_at TEXT NOT NULL
        );

        -- The open change reports, replaced by the next scan. integration_id is NULL on a version
        -- no integration covers. content is ChangeReportContent as JSON, so renaming a property in it, or in the
        -- types it carries, is a version bump. The Markdown is rendered on request, never stored.
        CREATE TABLE IF NOT EXISTS change_reports (
            ecosystem      TEXT NOT NULL,
            identifier     TEXT NOT NULL,
            integration_id TEXT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            from_version   TEXT NOT NULL,
            to_version     TEXT NOT NULL,
            severity       TEXT NOT NULL,
            is_suppressed  INTEGER NOT NULL DEFAULT 0,
            freeze_note    TEXT NOT NULL DEFAULT '',
            generated_at   TEXT NOT NULL,
            content        TEXT NOT NULL,
            PRIMARY KEY (ecosystem, identifier, from_version, to_version)
        );

        CREATE INDEX IF NOT EXISTS idx_change_reports_integration ON change_reports(integration_id);

        -- Keyed by GitHub repository (owner/name, lower case), so packages that share one share its
        -- listing. listing is a JSON MigrationGuideListing.
        CREATE TABLE IF NOT EXISTS repository_guides (
            repository TEXT NOT NULL PRIMARY KEY,
            listed_at  TEXT NOT NULL,
            listing    TEXT NOT NULL
        );

        -- What an integration's open update removes from the public API, so its two packages are
        -- downloaded once. comparison is a JSON PublicApiComparison.
        CREATE TABLE IF NOT EXISTS public_api_comparisons (
            integration_id TEXT NOT NULL PRIMARY KEY REFERENCES integrations(id) ON DELETE CASCADE,
            from_version   TEXT NOT NULL,
            to_version     TEXT NOT NULL,
            comparison     TEXT NOT NULL
        );

        -- What the enrichment sources answered about a version, so a repeat scan need not ask again. asked_of is
        -- a hash of the sources and the ody build. answer is a JSON SavedAnswer; another ody build never reads it.
        CREATE TABLE IF NOT EXISTS saved_answers (
            integration_id TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
            version        TEXT NOT NULL,
            asked_of       TEXT NOT NULL,
            saved_at       TEXT NOT NULL,
            answer         TEXT NOT NULL,
            PRIMARY KEY (integration_id, version)
        );

        INSERT INTO schema_version(id, version) VALUES (1, $v)
        ON CONFLICT(id) DO UPDATE SET version = excluded.version;
        """;

    /// <summary>
    /// Creates every table at the current shape, resetting first when the database on disk is at another
    /// version. Idempotent. Returns <c>true</c> when a reset ran.
    /// </summary>
    public static async Task<bool> ApplyAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS schema_version (
                id      INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                version INTEGER NOT NULL
            );
            """, null, cancellationToken).ConfigureAwait(false);

        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var (reset, untracked) = await ResetIfOtherVersionAsync(connection, transaction, cancellationToken)
            .ConfigureAwait(false);

        await ExecuteAsync(connection, Tables, transaction, cancellationToken, ("$v", CurrentSchemaVersion))
            .ConfigureAwait(false);

        await ReseedUntrackedIntentAsync(connection, transaction, untracked, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return reset;
    }

    private static async Task<(bool Reset, IReadOnlyList<(string Ecosystem, string Identifier)> Untracked)>
        ResetIfOtherVersionAsync(
            SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var read = connection.CreateCommand();
        read.Transaction = transaction;
        read.CommandText = "SELECT version FROM schema_version WHERE id = 1 LIMIT 1;";
        var existing = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

        if (existing is not long version || version == CurrentSchemaVersion)
        {
            return (false, []);
        }

        using var activity = OpenCliTelemetry.Source.StartActivity("store.reset");
        activity?.SetTag("from_version", version);
        activity?.SetTag("to_version", CurrentSchemaVersion);

        var untracked = await ReadUntrackedIntentAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        activity?.SetTag("preserved_untracked", untracked.Count);

        await ExecuteAsync(connection, """
            DROP TABLE IF EXISTS change_reports;
            DROP TABLE IF EXISTS occurrences;
            DROP TABLE IF EXISTS enrichment_sources;
            DROP TABLE IF EXISTS version_transitions;
            DROP TABLE IF EXISTS integration_versions;
            DROP TABLE IF EXISTS version_advisories;
            DROP TABLE IF EXISTS advisory_pass;
            DROP TABLE IF EXISTS transitive_packages;
            DROP TABLE IF EXISTS locked_ecosystems;
            DROP TABLE IF EXISTS repository_guides;
            DROP TABLE IF EXISTS public_api_comparisons;
            DROP TABLE IF EXISTS saved_answers;
            DROP TABLE IF EXISTS integrations;
            """, transaction, cancellationToken).ConfigureAwait(false);

        return (true, untracked);
    }

    /// <summary>
    /// The untracked integrations to keep across a reset, less the NuGet ones also tracked in another letter case. A
    /// missing <c>integrations</c> table, or one older than these columns, keeps none instead of failing.
    /// </summary>
    private static async Task<IReadOnlyList<(string Ecosystem, string Identifier)>> ReadUntrackedIntentAsync(
        SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var probe = connection.CreateCommand();
        probe.Transaction = transaction;
        probe.CommandText =
            "SELECT COUNT(*) FROM pragma_table_info('integrations') WHERE name IN ('identifier', 'is_tracked');";
        var matchingColumns = (long)(await probe.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        if (matchingColumns < 2)
        {
            return [];
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT ecosystem, identifier FROM integrations AS untracked
            WHERE is_tracked = 0
              AND NOT (ecosystem = $nuget AND EXISTS (
                SELECT 1 FROM integrations AS tracked
                WHERE tracked.is_tracked = 1
                  AND tracked.ecosystem = untracked.ecosystem
                  AND tracked.identifier = untracked.identifier COLLATE NOCASE));
            """;
        command.Parameters.AddWithValue("$nuget", NuGetEcosystem.Key);
        var pairs = new List<(string Ecosystem, string Identifier)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            pairs.Add((reader.GetString(0), reader.GetString(1)));
        }
        return pairs;
    }

    /// <summary>
    /// Inserts placeholder rows that keep <c>is_tracked = 0</c>. The next discover fills them in, and its upsert never
    /// changes <c>is_tracked</c>.
    /// </summary>
    private static async Task ReseedUntrackedIntentAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<(string Ecosystem, string Identifier)> untracked,
        CancellationToken cancellationToken)
    {
        if (untracked.Count == 0)
        {
            return;
        }

        var now = SqliteTimestamp.Format(DateTime.UtcNow);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO integrations(id, ecosystem, identifier, discovered_at, updated_at, is_tracked)
            VALUES ($id, $ecosystem, $identifier, $now, $now, 0)
            ON CONFLICT(ecosystem, identifier) DO NOTHING;
            """;
        var idParam = insert.Parameters.Add("$id", SqliteType.Text);
        var ecosystemParam = insert.Parameters.Add("$ecosystem", SqliteType.Text);
        var identifierParam = insert.Parameters.Add("$identifier", SqliteType.Text);
        insert.Parameters.AddWithValue("$now", now);

        await insert.ExecutePerRowAsync(untracked, row =>
        {
            idParam.Value = Guid.CreateVersion7().ToString("D");
            ecosystemParam.Value = row.Ecosystem;
            identifierParam.Value = row.Identifier;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection,
        string sql,
        SqliteTransaction? transaction,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
