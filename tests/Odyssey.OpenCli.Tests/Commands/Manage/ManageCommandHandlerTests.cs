using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Manage;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests.Commands.Manage;

public sealed class ManageCommandHandlerTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly OdysseyWorkspace _workspace;
    private readonly SqliteLocalStore _store;

    public ManageCommandHandlerTests()
    {
        _temp = TempWorkspace.Create("odyssey-manage");
        _workspace = _temp.Workspace;
        _store = new SqliteLocalStore(new SqliteWorkspaceConnection(_workspace, NullLogger.Instance));
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task RunAsync_Json_PrintsCurrentStateAsUnchanged()
    {
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("npm", "react", "19.0.0");
        var output = new StringWriter();

        var exitCode = await RunAsync(OutputFormat.Json, output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var root = JsonDocument.Parse(output.ToString()).RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("manage");
        await Assert.That(root.GetProperty("summary").GetProperty("total").GetInt32()).IsEqualTo(2);
        var states = root.GetProperty("ecosystems").EnumerateArray()
            .SelectMany(e => e.GetProperty("integrations").EnumerateArray())
            .Select(i => i.GetProperty("state").GetString() ?? string.Empty);
        await Assert.That(states.Distinct()).IsEquivalentTo(new[] { "unchanged" });
    }

    [Test]
    public async Task RunAsync_Interactive_ReviewRowsAreAllUnchanged()
    {
        await SeedAsync("nuget", "Polly", "8.4.0");
        var prompt = new FakeTrackingReviewPrompt();

        await RunInteractiveAsync(prompt);

        var rows = prompt.LastReview!.Groups.SelectMany(g => g.Rows).ToList();
        await Assert.That(rows.Select(r => r.State).Distinct()).IsEquivalentTo(new[] { ReviewState.Unchanged });
    }

    [Test]
    public async Task RunAsync_Interactive_AppliesUntrackFromReview()
    {
        await SeedAsync("nuget", "Polly", "8.4.0");
        var prompt = new FakeTrackingReviewPrompt([new TrackingChange("nuget", "Polly", IsTracked: false)]);

        await RunInteractiveAsync(prompt);

        var polly = (await _store.ListIntegrationsAsync(CancellationToken.None)).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.IsTracked).IsFalse();
    }

    [Test]
    public async Task RunAsync_Filter_ScopesReviewToEcosystem()
    {
        await SeedAsync("nuget", "Polly", "8.4.0");
        await SeedAsync("npm", "react", "19.0.0");
        var prompt = new FakeTrackingReviewPrompt();

        await RunInteractiveAsync(prompt, new DiscoveryFilter(["nuget"], null));

        await Assert.That(prompt.LastReview!.Groups.Select(g => g.Ecosystem)).IsEquivalentTo(new[] { "nuget" });
    }

    [Test]
    public async Task RunAsync_UnknownEcosystem_ReturnsInvalidUsage()
    {
        var error = new StringWriter();

        var exitCode = await RunAsync(OutputFormat.Text, new DiscoveryFilter(["pipy"], null), error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(error.ToString()).Contains("pipy");
    }

    [Test]
    public async Task RunAsync_NoWorkspace_SaysSoAndCreatesNothing()
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await RunAsync(OutputFormat.Json, output: output, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(error.ToString()).Contains("ody manage: no Odyssey workspace in");
        var root = JsonDocument.Parse(output.ToString()).RootElement;
        await Assert.That(root.GetProperty("summary").GetProperty("total").GetInt32()).IsEqualTo(0);
        await Assert.That(Directory.Exists(_workspace.WorkspaceDirectory)).IsFalse();
    }

    [Test]
    public async Task RunAsync_InteractiveNoWorkspace_CreatesNothing()
    {
        await RunInteractiveAsync(new FakeTrackingReviewPrompt());

        await Assert.That(Directory.Exists(_workspace.WorkspaceDirectory)).IsFalse()
            .Because("the interactive path saves the review's edits through the store, and an empty review has none");
    }

    [Test]
    public async Task RunAsync_InteractiveStoreRefusesTheEdits_ReportsTheStoreStepAndReturnsIoError()
    {
        await SeedAsync("nuget", "Polly", "8.4.0");
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_update BEFORE UPDATE ON integrations BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        var prompt = new FakeTrackingReviewPrompt([new TrackingChange("nuget", "Polly", IsTracked: false)]);
        var logger = new CapturingLogger<ManageCommandHandler>();
        var error = new StringWriter();

        var exitCode = await RunAsync(OutputFormat.Text, error: error, prompt: prompt, interactive: true, logger: logger);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody manage: failed to update tracking state: ");
        await Assert.That(logger.Messages(LogLevel.Error)).IsEquivalentTo(
            [$"Store step 'update tracking state' failed for manage at '{_workspace.RepositoryRoot}'."]);
    }

    private async Task RunInteractiveAsync(
        ITrackingReviewPrompt prompt, DiscoveryFilter? filter = null)
    {
        var exitCode = await RunAsync(OutputFormat.Text, filter, prompt: prompt, interactive: true);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
    }

    private async Task<int> RunAsync(
        OutputFormat format,
        DiscoveryFilter? filter = null,
        TextWriter? output = null,
        TextWriter? error = null,
        ITrackingReviewPrompt? prompt = null,
        bool interactive = false,
        ILogger<ManageCommandHandler>? logger = null)
    {
        var handler = new ManageCommandHandler(
            logger ?? NullLogger<ManageCommandHandler>.Instance,
            _workspace,
            _store,
            [new FakeEcosystemDiscoverer("nuget"), new FakeEcosystemDiscoverer("npm")],
            new TrackingReviewPresenter(prompt ?? new FakeTrackingReviewPrompt(), _store, _workspace));

        return await handler.RunAsync(
            filter ?? DiscoveryFilter.None,
            OutputContext.Text(output ?? new StringWriter(), error ?? new StringWriter())
                with
            { Format = format, Interactive = interactive },
            CancellationToken.None);
    }

    private async Task SeedAsync(string ecosystem, string identifier, string version)
    {
        await _store.InitializeAsync(CancellationToken.None);
        await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Ecosystem = ecosystem,
            Identifier = identifier,
            ResolvedVersion = version,
            DiscoveredAt = DateTime.UtcNow.AddDays(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-1),
        }, CancellationToken.None);
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
