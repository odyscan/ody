using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;
using static Odyssey.OpenCli.Tests.Store.SqliteLocalStoreSetup;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteLocalStoreSchemaTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task InitializeAsync_CreatesDatabaseFile()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.InitializeAsync(CancellationToken.None);

        await Assert.That(File.Exists(_temp.Workspace.DatabasePath)).IsTrue();
    }

    /// <summary>A store applies the schema once, so the second apply has to come from a second store.</summary>
    [Test]
    public async Task InitializeAsync_IsIdempotent()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        var second = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await second.InitializeAsync(CancellationToken.None);

        var integrations = await second.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.Select(i => i.Identifier)).IsEquivalentTo(["Polly"]);
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    public async Task InitializeAsync_OutdatedSchema_DropsLegacyDataAndRebuildsAtCurrentVersion(int seedVersion)
    {
        await SeedLegacyDatabaseAsync(seedVersion);

        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        await Assert.That(await store.ListIntegrationsAsync(CancellationToken.None)).IsEmpty()
            .Because("an outdated schema is reset, not migrated, so no half-migrated row is left with an unresolvable feed");

        await store.UpsertIntegrationAsync(SampleIntegration("Fresh", "1.0.0"), CancellationToken.None);
        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.Select(i => i.Identifier)).IsEquivalentTo(["Fresh"]);
    }

    [Test]
    public async Task InitializeAsync_OutdatedSchema_IsIdempotent()
    {
        await SeedLegacyDatabaseAsync(3);
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Fresh", "1.0.0"), CancellationToken.None);

        var second = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await second.InitializeAsync(CancellationToken.None);

        var integrations = await second.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations.Select(i => i.Identifier)).IsEquivalentTo(["Fresh"])
            .Because("the reset must not run again on a database the first store already brought current");
    }

    [Test]
    public async Task InitializeAsync_SchemaBump_PreservesUntrackedIntent()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        await store.UpsertIntegrationAsync(SampleIntegration("Serilog", "3.1.0"), CancellationToken.None);
        var untracked = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);
        await store.SetTrackingAsync([untracked.Id], tracked: false, CancellationToken.None);

        await _temp.LowerSchemaVersionAsync();

        var upgraded = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await upgraded.InitializeAsync(CancellationToken.None);

        var survivingPolly = await FindIntegrationAsync(upgraded, "nuget", "Polly");
        await Assert.That(survivingPolly).IsNotNull();
        await Assert.That(survivingPolly!.IsTracked).IsFalse();

        await Assert.That(await FindIntegrationAsync(upgraded, "nuget", "Serilog")).IsNull()
            .Because("a tracked integration is not re-seeded; it comes back on the next discover");

        var rediscovered = SampleIntegration("Polly", "8.1.0") with { Id = Guid.NewGuid(), IsTracked = true };
        await upgraded.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        var afterDiscover = await FindIntegrationAsync(upgraded, "nuget", "Polly");
        await Assert.That(afterDiscover!.IsTracked).IsFalse();
        await Assert.That(afterDiscover.ResolvedVersion).IsEqualTo("8.1.0");
    }

    [Test]
    public async Task InitializeAsync_SchemaBump_TrackedRowsAreNotReseeded()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Serilog", "3.1.0"), CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        await _temp.LowerSchemaVersionAsync();

        var upgraded = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await upgraded.InitializeAsync(CancellationToken.None);

        await Assert.That(await upgraded.ListIntegrationsAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task InitializeAsync_SchemaBumpInterrupted_PreservesUntrackedIntentOnRetry()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var untracked = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);
        await store.SetTrackingAsync([untracked.Id], tracked: false, CancellationToken.None);

        await _temp.LowerSchemaVersionAsync();

        await _temp.ExecuteAsync("""
            CREATE TRIGGER halt_upgrade BEFORE UPDATE ON schema_version
            BEGIN SELECT RAISE(ABORT, 'interrupted'); END;
            """);

        await Assert.That(async () => await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None))
            .Throws<SqliteException>()
            .Because("the trigger aborts as the version bump lands, before the untracked set is re-seeded; it is on "
                + "schema_version, the one table the reset keeps");

        await _temp.ExecuteAsync("DROP TRIGGER halt_upgrade;");

        var retried = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await retried.InitializeAsync(CancellationToken.None);

        var survivingPolly = await FindIntegrationAsync(retried, "nuget", "Polly");
        await Assert.That(survivingPolly).IsNotNull();
        await Assert.That(survivingPolly!.IsTracked).IsFalse();
    }

    [Test]
    public async Task Operations_WithoutInitializeAsync_CreateTheDatabaseOnFirstUse()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        var found = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(found).IsNotNull();
    }

    [Test]
    public async Task AdvisoryReads_WithoutInitializeAsync_AnswerFromAFreshDatabase()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set).IsNull();
    }

    [Test]
    public async Task ChangeReportReads_WithoutInitializeAsync_AnswerFromAFreshDatabase()
    {
        var store = new ChangeReportStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await Assert.That(await store.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task InitializeAsync_SchemaVersionRow_IsFixedToIdOne()
    {
        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);
        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);

        await using var connection = new SqliteConnection(_temp.ConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, version FROM schema_version;";
        await using var reader = await cmd.ExecuteReaderAsync();

        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt64(0)).IsEqualTo(1L);
        await Assert.That(reader.GetInt64(1)).IsEqualTo((long)LocalStoreSchema.CurrentSchemaVersion);
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Each no-op SELECT fails if a table or column is missing.</summary>
    [Test]
    public async Task InitializeAsync_CreatesIntegrationVersionsAndVersionTransitionsTables()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        await using var connection = new SqliteConnection(_temp.ConnectionString);
        await connection.OpenAsync();

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT id, integration_id, version, released_at, release_notes, metadata FROM integration_versions WHERE 1 = 0;";
            await cmd.ExecuteReaderAsync();
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT id, integration_id, from_version_id, to_version_id, has_breaking_changes, metadata FROM version_transitions WHERE 1 = 0;";
            await cmd.ExecuteReaderAsync();
        }
    }

    [Test]
    public async Task InitializeAsync_OutdatedSchema_LeavesNoTableUnderTheOldScanNames()
    {
        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);
        await _temp.ExecuteAsync("CREATE TABLE scan_versions (id TEXT); CREATE TABLE scan_transitions (id TEXT);");
        await _temp.LowerSchemaVersionAsync();

        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);

        await Assert.That(await TableExistsAsync("integration_versions")).IsTrue();
        await Assert.That(await TableExistsAsync("version_transitions")).IsTrue();
        await Assert.That(await TableExistsAsync("scan_versions")).IsFalse()
            .Because("the tables were renamed, and without dropping the old names an upgraded database keeps orphan "
                + "tables nothing reads");
        await Assert.That(await TableExistsAsync("scan_transitions")).IsFalse();
    }

    [Test]
    public async Task InitializeAsync_ScanTables_CascadeOnIntegrationDelete()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var integration = SampleIntegration("Polly", "8.0.0");
        await store.UpsertIntegrationAsync(integration, CancellationToken.None);

        var versionId = Guid.NewGuid();
        var transitionId = Guid.NewGuid();
        var fromId = Guid.NewGuid();

        await using (var connection = new SqliteConnection(_temp.ConnectionString))
        {
            await connection.OpenAsync();

            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO integration_versions(id, integration_id, version, released_at, release_notes, metadata, created_at)
                    VALUES ($id, $integration_id, '1.0.0', '2026-01-01T00:00:00.0000000Z', '', NULL, '2026-01-01T00:00:00.0000000Z');
                    """;
                cmd.Parameters.AddWithValue("$id", versionId.ToString("D"));
                cmd.Parameters.AddWithValue("$integration_id", integration.Id.ToString("D"));
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO version_transitions(id, integration_id, from_version_id, to_version_id, has_breaking_changes, metadata)
                    VALUES ($id, $integration_id, $from, $to, 0, NULL);
                    """;
                cmd.Parameters.AddWithValue("$id", transitionId.ToString("D"));
                cmd.Parameters.AddWithValue("$integration_id", integration.Id.ToString("D"));
                cmd.Parameters.AddWithValue("$from", fromId.ToString("D"));
                cmd.Parameters.AddWithValue("$to", versionId.ToString("D"));
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM integrations WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", integration.Id.ToString("D"));
                await cmd.ExecuteNonQueryAsync();
            }
        }

        await using var read = new SqliteConnection(_temp.ConnectionString);
        await read.OpenAsync();

        await using var versionCount = read.CreateCommand();
        versionCount.CommandText = "SELECT COUNT(*) FROM integration_versions WHERE integration_id = $id;";
        versionCount.Parameters.AddWithValue("$id", integration.Id.ToString("D"));
        await Assert.That((long)(await versionCount.ExecuteScalarAsync())!).IsEqualTo(0L);

        await using var transitionCount = read.CreateCommand();
        transitionCount.CommandText = "SELECT COUNT(*) FROM version_transitions WHERE integration_id = $id;";
        transitionCount.Parameters.AddWithValue("$id", integration.Id.ToString("D"));
        await Assert.That((long)(await transitionCount.ExecuteScalarAsync())!).IsEqualTo(0L);
    }

    [Test]
    public async Task InitializeAsync_NewerSchema_DropsItsDataAndRestoresTheCurrentVersion()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        await using (var setup = new SqliteConnection(_temp.ConnectionString))
        {
            await setup.OpenAsync();
            await using var update = setup.CreateCommand();
            update.CommandText = "UPDATE schema_version SET version = $v WHERE id = 1;";
            update.Parameters.AddWithValue("$v", LocalStoreSchema.CurrentSchemaVersion + 1);
            await update.ExecuteNonQueryAsync();
        }

        var next = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await next.InitializeAsync(CancellationToken.None);

        await Assert.That(await next.ListIntegrationsAsync(CancellationToken.None)).IsEmpty()
            .Because("a newer CLI may have written rows in a shape this one cannot read");

        await using var read = new SqliteConnection(_temp.ConnectionString);
        await read.OpenAsync();
        await using var cmd = read.CreateCommand();
        cmd.CommandText = "SELECT id, version FROM schema_version;";
        await using var reader = await cmd.ExecuteReaderAsync();

        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt64(0)).IsEqualTo(1L);
        await Assert.That(reader.GetInt64(1)).IsEqualTo((long)LocalStoreSchema.CurrentSchemaVersion);
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    private async Task<bool> TableExistsAsync(string table)
    {
        await using var connection = new SqliteConnection(_temp.ConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        cmd.Parameters.AddWithValue("$name", table);
        return (long)(await cmd.ExecuteScalarAsync())! > 0;
    }

    /// <summary>The reset drops tables by name, so the legacy column shape does not matter.</summary>
    private async Task SeedLegacyDatabaseAsync(int version)
    {
        _temp.Workspace.EnsureCreated();
        await using var connection = new SqliteConnection(_temp.ConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE schema_version (
                id      INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                version INTEGER NOT NULL
            );
            CREATE TABLE integrations (
                id               TEXT NOT NULL PRIMARY KEY,
                ecosystem        TEXT NOT NULL,
                name             TEXT NOT NULL,
                resolved_version TEXT NULL,
                discovered_at    TEXT NOT NULL,
                updated_at       TEXT NOT NULL,
                UNIQUE(ecosystem, name)
            );
            CREATE TABLE occurrences (
                integration_id     TEXT NOT NULL REFERENCES integrations(id) ON DELETE CASCADE,
                manifest_path      TEXT NOT NULL,
                version_constraint TEXT NULL,
                resolved_version   TEXT NULL,
                PRIMARY KEY (integration_id, manifest_path)
            );
            INSERT INTO schema_version(id, version) VALUES (1, $version);
            INSERT INTO integrations(id, ecosystem, name, resolved_version, discovered_at, updated_at)
            VALUES ('11111111-1111-1111-1111-111111111111', 'nuget', 'LegacyPackage', '1.0.0',
                    '2026-01-01T00:00:00.0000000Z', '2026-01-01T00:00:00.0000000Z');
            INSERT INTO occurrences(integration_id, manifest_path, version_constraint, resolved_version)
            VALUES ('11111111-1111-1111-1111-111111111111', 'legacy.csproj', NULL, '1.0.0');
            """;
        cmd.Parameters.AddWithValue("$version", version);
        await cmd.ExecuteNonQueryAsync();
    }
}
