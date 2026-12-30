using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

internal sealed class DiscoverCommandHandlerFixture : IDisposable
{
    private readonly TempWorkspace _temp;

    internal string RepoRoot { get; }
    internal OdysseyWorkspace Workspace { get; }
    internal SqliteLocalStore Store { get; }
    internal TransitivePackageStore TransitivePackages { get; }

    /// <summary>One connection behind both stores, as <c>AddOpenCliStore</c> wires them.</summary>
    public DiscoverCommandHandlerFixture()
    {
        _temp = TempWorkspace.Create("odyssey-handler");
        RepoRoot = _temp.Root;
        Workspace = _temp.Workspace;
        var connection = new SqliteWorkspaceConnection(Workspace);
        Store = new SqliteLocalStore(connection);
        TransitivePackages = new TransitivePackageStore(connection, BuiltInEcosystems.Facts);
    }

    public void Dispose() => _temp.Dispose();

    internal async Task<int> RunAsync(IDiscoveryEngine engine, DiscoverRun? run = null)
    {
        run ??= new DiscoverRun();
        var (filter, prune, untrackAbsent, error, prompt) =
            (run.Filter, run.Prune, run.UntrackAbsent, run.Error, run.Prompt);
        var (format, output, logger, interactive) = (run.Format, run.Output, run.Logger, run.Interactive);
        var userNpmrcInRepoNotOnMachine = RepoRoot;
        var persistence = new DiscoveryPersistence(
            Workspace,
            Store,
            TransitivePackages,
            new FeedResolverFactory(
                Workspace,
                new NuGetConfigReader(new RealFileSystem(), NullLogger<NuGetConfigReader>.Instance),
                new NpmConfigReader(
                    new RealFileSystem(), NullLogger<NpmConfigReader>.Instance, userConfigDirectory: userNpmrcInRepoNotOnMachine)));
        var handler = new DiscoverCommandHandler(
            logger ?? NullLogger<DiscoverCommandHandler>.Instance,
            Workspace,
            Store,
            engine,
            [new FakeEcosystemDiscoverer("nuget"), new FakeEcosystemDiscoverer("npm")],
            new TrackingReviewPresenter(prompt ?? new FakeTrackingReviewPrompt(), Store, Workspace),
            persistence,
            BuiltInEcosystems.Facts);

        return await handler.RunAsync(
            new DiscoverOptions(prune, untrackAbsent),
            filter ?? DiscoveryFilter.None,
            OutputContext.Text(output ?? new StringWriter(), error ?? new StringWriter())
                with
            { Format = format, Interactive = interactive },
            CancellationToken.None);
    }

    /// <summary>
    /// Raw SQL against the workspace database, for tests that plant a trigger to make the store fail one step.
    /// </summary>
    internal async Task ExecuteSqlAsync(string sql)
    {
        await Store.InitializeAsync(CancellationToken.None);
        await using var connection = new SqliteConnection($"Data Source={Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    internal async Task SeedIntegrationAsync(string ecosystem, string name, string version)
    {
        await Store.InitializeAsync(CancellationToken.None);
        await Store.UpsertIntegrationAsync(new InventoryEntry
        {
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = version,
            DiscoveredAt = DateTime.UtcNow.AddDays(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-1),
        }, CancellationToken.None);
    }

    internal static ConsolidatedIntegration Integration(string ecosystem, string name, string version)
        => new(ecosystem, name, version,
            [new IntegrationOccurrence("src/App.csproj", null, version, IsFrozen: true)]);

    internal async Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync()
    {
        await Store.InitializeAsync(CancellationToken.None);
        return await Store.ListIntegrationsAsync(CancellationToken.None);
    }

    /// <summary>How a test runs discover; the defaults are a plain text run with no flags and no filter.</summary>
    internal sealed record DiscoverRun
    {
        public DiscoveryFilter? Filter { get; init; }

        public bool Prune { get; init; }

        public bool UntrackAbsent { get; init; }

        public TextWriter? Error { get; init; }

        public ITrackingReviewPrompt? Prompt { get; init; }

        public OutputFormat Format { get; init; } = OutputFormat.Text;

        public TextWriter? Output { get; init; }

        public ILogger<DiscoverCommandHandler>? Logger { get; init; }

        public bool Interactive { get; init; }
    }
}
