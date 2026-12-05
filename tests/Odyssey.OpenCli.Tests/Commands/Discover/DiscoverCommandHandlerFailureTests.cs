using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerFailureTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();
    private readonly OdysseyWorkspace _workspace;

    public DiscoverCommandHandlerFailureTests()
    {
        _workspace = _fixture.Workspace;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_UnknownEcosystem_ReturnsInvalidUsage()
    {
        var engine = new FakeDiscoveryEngine([]);
        var error = new StringWriter();

        var exitCode = await RunAsync(engine, filter: new DiscoveryFilter(["pipy"], null), error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(error.ToString()).Contains("pipy");
        await Assert.That(error.ToString()).Contains("nuget");
    }

    [Test]
    public async Task RunAsync_EngineThrowsIoException_ReturnsIoError()
    {
        var engine = new FakeDiscoveryEngine(new IOException("disk gone"));

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).Contains("disk gone");
    }

    [Test]
    public async Task RunAsync_StoreCannotBeOpened_ReturnsIoError()
    {
        Directory.CreateDirectory(_workspace.DatabasePath);
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody discover: failed to set up local store: ");
    }

    [Test]
    public async Task RunAsync_StoreCannotReadTheBaseline_ReturnsIoError()
    {
        await ExecuteSqlAsync("ALTER TABLE integrations RENAME TO integrations_gone;");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody discover: failed to read local store: ");
    }

    [Test]
    public async Task RunAsync_StoreRefusesTheIntegrations_ReturnsIoError()
    {
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_insert BEFORE INSERT ON integrations BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody discover: failed to save integrations: ");
    }

    [Test]
    public async Task RunAsync_StoreRefusesTheTransitivePackages_ReturnsIoError()
    {
        await ExecuteSqlAsync("""
            INSERT INTO locked_ecosystems(ecosystem) VALUES ('nuget');
            CREATE TRIGGER refuse_delete BEFORE DELETE ON locked_ecosystems BEGIN SELECT RAISE(ABORT, 'refused'); END;
            """);
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError)
            .Because("replacing the transitive packages clears the in-scope lock status first, "
                + "which the trigger refuses");
        await Assert.That(error.ToString()).StartsWith("ody discover: failed to save transitive packages: ");
    }

    [Test]
    public async Task RunAsync_StoreRefusesToPruneAbsentIntegrations_WarnsThatStaleRowsRemain()
    {
        await SeedIntegrationAsync("nuget", "Gone", "1.0.0");
        await ExecuteSqlAsync(
            "CREATE TRIGGER refuse_delete BEFORE DELETE ON integrations BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var logger = new CapturingLogger<DiscoverCommandHandler>();

        var error = new StringWriter();
        var exitCode = await RunAsync(engine, prune: true, error: error, logger: logger);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.IoError);
        await Assert.That(error.ToString()).StartsWith("ody discover: failed to clean up absent integrations: ");
        await Assert.That(logger.Warnings).Contains(
            "This run's integrations were saved, but absent integrations were not cleaned up; old rows remain.");
    }

    private Task<int> RunAsync(
        IDiscoveryEngine engine,
        DiscoveryFilter? filter = null,
        bool prune = false,
        TextWriter? error = null,
        ILogger<DiscoverCommandHandler>? logger = null) =>
        _fixture.RunAsync(engine, new() { Filter = filter, Prune = prune, Error = error, Logger = logger });

    private Task ExecuteSqlAsync(string sql) => _fixture.ExecuteSqlAsync(sql);

    private Task SeedIntegrationAsync(string ecosystem, string name, string version) =>
        _fixture.SeedIntegrationAsync(ecosystem, name, version);
}
