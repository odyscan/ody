using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Commands.Tracking;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Commands.Tracking;

public sealed class TrackingCommandHandlerTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly OdysseyWorkspace _workspace;
    private readonly SqliteLocalStore _store;

    public TrackingCommandHandlerTests()
    {
        _temp = TempWorkspace.Create("odyssey-tracking");
        _workspace = _temp.Workspace;
        _store = new SqliteLocalStore(new SqliteWorkspaceConnection(_workspace, NullLogger.Instance));
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task RunAsync_Untrack_FlipsMatchedTrackedIntegrationsToUntracked()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        await SeedIntegrationAsync("nuget", "Polly", tracked: true);

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter([], "Serilog"));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Serilog").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Identifier == "Polly").IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_Track_FlipsMatchedUntrackedIntegrationsToTracked()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: false);

        var exitCode = await RunAsync(tracked: true, filter: new DiscoveryFilter([], "Serilog"));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Serilog").IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_NameGlob_OnlyMatchingNamesAreAffected()
    {
        await SeedIntegrationAsync("nuget", "Microsoft.Extensions.Http", tracked: true);
        await SeedIntegrationAsync("nuget", "Microsoft.Extensions.Logging", tracked: true);
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter([], "Microsoft.*"));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        var untracked = integrations.Where(i => !i.IsTracked).Select(i => i.Identifier).ToHashSet();
        await Assert.That(untracked).IsEquivalentTo(
            ["Microsoft.Extensions.Http", "Microsoft.Extensions.Logging"]);
    }

    [Test]
    public async Task RunAsync_EcosystemScope_DisambiguatesSameNameAcrossEcosystems()
    {
        await SeedIntegrationAsync("nuget", "shared", tracked: true);
        await SeedIntegrationAsync("npm", "shared", tracked: true);

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter(["npm"], "shared"));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Ecosystem == "npm").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Ecosystem == "nuget").IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_NoScope_ReturnsInvalidUsageAndChangesNothing()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        var error = new StringWriter();

        var exitCode = await RunAsync(tracked: false, filter: DiscoveryFilter.None, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(error.ToString()).Contains("--identifier");
        await Assert.That(error.ToString()).Contains("--ecosystem");
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_UnknownEcosystem_ReturnsInvalidUsage()
    {
        var error = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, filter: new DiscoveryFilter(["pipy"], "Serilog"), error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(error.ToString()).Contains("pipy");
        await Assert.That(error.ToString()).Contains("nuget");
    }

    [Test]
    public async Task RunAsync_ZeroMatches_ReturnsSuccessAndWritesInformationalNote()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, filter: new DiscoveryFilter([], "Nonexistent.*"), output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(output.ToString()).Contains("No integrations matched");
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_OnlyChangedRowsAreWritten_AlreadyInStateRowKeepsUpdatedAt()
    {
        await SeedIntegrationAsync("nuget", "AlreadyOff", tracked: false);
        await SeedIntegrationAsync("nuget", "FlipsOff", tracked: true);

        var before = (await ReadIntegrationsAsync())
            .ToDictionary(i => i.Identifier, i => i.UpdatedAt);

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter([], "*"));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var after = (await ReadIntegrationsAsync()).ToDictionary(i => i.Identifier, i => i);

        await Assert.That(after["AlreadyOff"].UpdatedAt).IsEqualTo(before["AlreadyOff"]);
        await Assert.That(after["FlipsOff"].IsTracked).IsFalse();
        await Assert.That(after["FlipsOff"].UpdatedAt).IsGreaterThan(before["FlipsOff"]);
    }

    [Test]
    public async Task RunAsync_TextOutput_ListsFlippedIntegrationsAndAlreadyInStateCount()
    {
        await SeedIntegrationAsync("nuget", "AlreadyOff", tracked: false);
        await SeedIntegrationAsync("nuget", "FlipsOff", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter([], "*"), output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var text = output.ToString();
        await Assert.That(text).Contains("FlipsOff");
        await Assert.That(text).DoesNotContain("AlreadyOff");
        await Assert.That(text).Contains("1 already");
    }

    [Test]
    public async Task RunAsync_JsonOutput_EmitsStructuredResult()
    {
        await SeedIntegrationAsync("nuget", "AlreadyOff", tracked: false);
        await SeedIntegrationAsync("nuget", "FlipsOff", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, format: OutputFormat.Json, filter: new DiscoveryFilter([], "*"), output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("untrack");
        await Assert.That(root.GetProperty("tracked").GetBoolean()).IsFalse();
        await Assert.That(root.GetProperty("matched").GetInt32()).IsEqualTo(2);
        await Assert.That(root.GetProperty("changed").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("alreadyInState").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("integrations").GetArrayLength()).IsEqualTo(1);
    }

    [Test]
    public async Task RunAsync_AllMatchedAlreadyInState_WritesAllAlreadyNoteAndChangesNothing()
    {
        await SeedIntegrationAsync("nuget", "OffOne", tracked: false);
        await SeedIntegrationAsync("nuget", "OffTwo", tracked: false);
        var before = (await ReadIntegrationsAsync()).ToDictionary(i => i.Identifier, i => i.UpdatedAt);
        var output = new StringWriter();

        var exitCode = await RunAsync(tracked: false, filter: new DiscoveryFilter([], "*"), output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var text = output.ToString();
        await Assert.That(text).Contains("All 2 matched");
        await Assert.That(text).Contains("already untracked");
        await Assert.That(text).DoesNotContain("Untracked");
        var after = (await ReadIntegrationsAsync()).ToDictionary(i => i.Identifier, i => i.UpdatedAt);
        await Assert.That(after["OffOne"]).IsEqualTo(before["OffOne"]);
        await Assert.That(after["OffTwo"]).IsEqualTo(before["OffTwo"]);
    }

    [Test]
    public async Task RunAsync_JsonOutput_IncludesScopeObject()
    {
        await SeedIntegrationAsync("nuget", "FlipsOff", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false,
            format: OutputFormat.Json,
            filter: new DiscoveryFilter(["nuget"], "Flips*"),
            output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(output.ToString());
        var scope = document.RootElement.GetProperty("scope");
        var identifiers = scope.GetProperty("identifiers").EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
        await Assert.That(identifiers).IsEquivalentTo(["Flips*"]);
        var ecosystems = scope.GetProperty("ecosystems").EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
        await Assert.That(ecosystems).IsEquivalentTo(["nuget"]);
    }

    [Test]
    public async Task RunAsync_JsonOutputNoIdentifierPattern_SerializesEmptyIdentifiersAndPatterns()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false,
            format: OutputFormat.Json,
            filter: new DiscoveryFilter(["nuget"], null),
            output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(output.ToString());
        var scope = document.RootElement.GetProperty("scope");
        await Assert.That(scope.GetProperty("identifiers").GetArrayLength()).IsEqualTo(0);
        await Assert.That(document.RootElement.GetProperty("patterns").GetArrayLength()).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_JsonOutputSeveralPatterns_CountsEachPatternAndChangesAnOverlapOnce()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        await SeedIntegrationAsync("nuget", "Serilog.Sinks.Console", tracked: false);
        await SeedIntegrationAsync("nuget", "Polly", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false,
            format: OutputFormat.Json,
            filter: new DiscoveryFilter([], "Serilog*", "serilog", "Nothing.*"),
            output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;
        var identifiers = root.GetProperty("scope").GetProperty("identifiers").EnumerateArray()
            .Select(e => e.GetString() ?? string.Empty).ToList();
        await Assert.That(identifiers).IsEquivalentTo(["Serilog*", "serilog", "Nothing.*"], CollectionOrdering.Matching);
        var patterns = root.GetProperty("patterns").EnumerateArray()
            .Select(p => (
                p.GetProperty("identifier").GetString() ?? string.Empty,
                p.GetProperty("matched").GetInt32(),
                p.GetProperty("changed").GetInt32(),
                p.GetProperty("alreadyInState").GetInt32()))
            .ToList();
        await Assert.That(patterns).IsEquivalentTo(
            [("Serilog*", 2, 1, 1), ("serilog", 1, 1, 0), ("Nothing.*", 0, 0, 0)], CollectionOrdering.Matching);
        await Assert.That(root.GetProperty("matched").GetInt32()).IsEqualTo(2);
        await Assert.That(root.GetProperty("changed").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("alreadyInState").GetInt32()).IsEqualTo(1);
        var changed = root.GetProperty("integrations").EnumerateArray()
            .Select(i => i.GetProperty("identifier").GetString() ?? string.Empty).ToList();
        await Assert.That(changed).IsEquivalentTo(["Serilog"])
            .Because("a row two patterns match is changed and listed once");
    }

    [Test]
    public async Task RunAsync_TextOutputSeveralPatternsMatchNothing_NamesEveryPattern()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        var output = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, filter: new DiscoveryFilter(["nuget"], "Nothing.*", "Missing"), output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(output.ToString().TrimEnd())
            .IsEqualTo("No integrations matched identifier 'Nothing.*' or 'Missing', ecosystem nuget.");
    }

    [Test]
    public async Task RunAsync_TextOutputOnePatternMatchesNothing_KeepsTheScopeLine()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        var output = new StringWriter();

        await RunAsync(tracked: false, filter: new DiscoveryFilter(["nuget"], "Nothing.*"), output: output);

        await Assert.That(output.ToString().TrimEnd())
            .IsEqualTo("No integrations matched identifier 'Nothing.*', ecosystem nuget.");
    }

    [Test]
    public async Task RunAsync_NoWorkspace_SaysSoAndCreatesNothing()
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, format: OutputFormat.Json, filter: new DiscoveryFilter([], "*"), output: output, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(error.ToString()).Contains("ody untrack: no Odyssey workspace in");
        await Assert.That(error.ToString()).Contains("Run 'ody discover' first.");
        using var document = JsonDocument.Parse(output.ToString());
        await Assert.That(document.RootElement.GetProperty("matched").GetInt32()).IsEqualTo(0);
        await Assert.That(Directory.Exists(_workspace.WorkspaceDirectory)).IsFalse();
    }

    [Test]
    public async Task RunAsync_StoreRefusesTheUpdate_ReportsTheStoreStepAndReturnsIoError()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_update BEFORE UPDATE ON integrations BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        var logger = new CapturingLogger<TrackingCommandHandler>();
        var error = new StringWriter();

        var exitCode = await RunAsync(
            tracked: false, filter: new DiscoveryFilter([], "Serilog"), error: error, logger: logger);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody untrack: failed to update tracking state: ");
        await Assert.That(logger.Messages(LogLevel.Error)).IsEquivalentTo(
            [$"Store step 'update tracking state' failed for untrack at '{_workspace.RepositoryRoot}'."]);
    }

    private async Task<int> RunAsync(
        bool tracked,
        DiscoveryFilter filter,
        OutputFormat format = OutputFormat.Text,
        TextWriter? output = null,
        TextWriter? error = null,
        ILogger<TrackingCommandHandler>? logger = null)
    {
        var handler = new TrackingCommandHandler(
            logger ?? NullLogger<TrackingCommandHandler>.Instance,
            _store,
            _workspace,
            [new FakeEcosystemDiscoverer("nuget"), new FakeEcosystemDiscoverer("npm")]);

        return await handler.RunAsync(
            tracked,
            filter,
            OutputContext.Text(output ?? new StringWriter(), error ?? new StringWriter()) with { Format = format },
            CancellationToken.None);
    }

    private async Task SeedIntegrationAsync(string ecosystem, string name, bool tracked)
    {
        await _store.InitializeAsync(CancellationToken.None);
        await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = "1.0.0",
            DiscoveredAt = DateTime.UtcNow.AddDays(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-1),
            IsTracked = tracked,
        }, CancellationToken.None);
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await _store.InitializeAsync(CancellationToken.None);
        await using var connection = new SqliteConnection($"Data Source={_workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync()
    {
        await _store.InitializeAsync(CancellationToken.None);
        return await _store.ListIntegrationsAsync(CancellationToken.None);
    }
}
