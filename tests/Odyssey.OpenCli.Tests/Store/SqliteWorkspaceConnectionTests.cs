using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteWorkspaceConnectionTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-conn");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task OpenAsync_FreshWorkspace_CreatesTheDatabaseAtTheCurrentSchema()
    {
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);

        await using var opened = await connection.OpenAsync(CancellationToken.None);

        await using var command = opened.CreateCommand();
        command.CommandText = "SELECT version FROM schema_version;";
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo((long)LocalStoreSchema.CurrentSchemaVersion);
    }

    [Test]
    public async Task OpenAsync_UncreatableDatabase_ThrowsThenSucceedsOnceTheCauseIsGone()
    {
        Directory.CreateDirectory(_temp.Workspace.DatabasePath);
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);

        await Assert.That(async () => await connection.OpenAsync(CancellationToken.None))
            .Throws<SqliteException>();

        Directory.Delete(_temp.Workspace.DatabasePath);
        await using var opened = await connection.OpenAsync(CancellationToken.None);
        await Assert.That(await CountIntegrationsAsync(opened)).IsEqualTo(0L)
            .Because("the failed open must not count as the one-time schema setup");
    }

    [Test]
    public async Task OpenAsync_CancelledFirstOpen_ThrowsThenSucceedsWithALiveToken()
    {
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.That(async () => await connection.OpenAsync(cancelled.Token))
            .Throws<OperationCanceledException>();

        await using var opened = await connection.OpenAsync(CancellationToken.None);
        await Assert.That(await CountIntegrationsAsync(opened)).IsEqualTo(0L);
    }

    [Test]
    public async Task OpenAsync_ConcurrentFirstOpens_AllSeeTheSchema()
    {
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);

        var opens = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var opened = await connection.OpenAsync(CancellationToken.None);
            return await CountIntegrationsAsync(opened);
        }));

        await Assert.That(opens).IsEquivalentTo(Enumerable.Repeat(0L, 8));
    }

    [Test]
    public async Task OpenAsync_FirstOpen_TracesTheSchemaApplyOnce()
    {
        var spans = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OpenCliTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);

        using var scopeToThisTest = OpenCliTelemetry.Source.StartActivity("test.parent");
        await (await connection.OpenAsync(CancellationToken.None)).DisposeAsync();
        await (await connection.OpenAsync(CancellationToken.None)).DisposeAsync();

        var applies = spans.Where(s => s.OperationName == "store.schema.apply" && s.ParentSpanId == scopeToThisTest!.SpanId).ToList();
        await Assert.That(applies).Count().IsEqualTo(1)
            .Because("without InitializeAsync the schema work runs inside whichever store call comes first, so it "
                + "needs a span of its own or that call just looks slow");
#pragma warning disable TUnitAssertions0015 // The tag value is an object, which has no IsTrue/IsFalse.
        await Assert.That(applies[0].GetTagItem("reset")).IsEqualTo(false);
#pragma warning restore TUnitAssertions0015
    }

    [Test]
    public async Task BuildConnectionString_NullWorkspace_Throws()
    {
        await Assert.That(() => SqliteWorkspaceConnection.BuildConnectionString(null!))
            .Throws<ArgumentNullException>();
    }

    private static async Task<long> CountIntegrationsAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM integrations;";
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
