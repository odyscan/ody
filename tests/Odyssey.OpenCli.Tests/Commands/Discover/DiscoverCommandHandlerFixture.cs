using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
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

namespace Odyssey.OpenCli.Tests.Commands.Discover;

internal sealed class DiscoverCommandHandlerFixture : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly List<ServiceProvider> _scopeProviders = [];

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
        var connection = new SqliteWorkspaceConnection(Workspace, NullLogger.Instance);
        Store = new SqliteLocalStore(connection);
        TransitivePackages = new TransitivePackageStore(connection);
    }

    public void Dispose()
    {
        foreach (var provider in _scopeProviders)
        {
            provider.Dispose();
        }
        _temp.Dispose();
    }

    internal async Task<int> RunAsync(IDiscoveryEngine engine, DiscoverRun? run = null)
    {
        run ??= new DiscoverRun();
        var (filter, prune, untrackAbsent, noEnrichment, error, prompt) =
            (run.Filter, run.Prune, run.UntrackAbsent, run.NoEnrichment, run.Error, run.Prompt);
        var (scopeFactory, format, output, logger, interactive) =
            (run.ScopeFactory, run.Format, run.Output, run.Logger, run.Interactive);
        var userNpmrcInRepoNotOnMachine = RepoRoot;
        var persistence = new DiscoveryPersistence(
            Workspace,
            Store,
            TransitivePackages,
            new FeedResolverFactory(
                Workspace,
                new NuGetConfigReader(new RealFileSystem(), NullLogger<NuGetConfigReader>.Instance),
                new NpmConfigReader(
                    new RealFileSystem(), NullLogger<NpmConfigReader>.Instance, userConfigDirectory: userNpmrcInRepoNotOnMachine)),
            new EnrichmentSourceBackfill(
                NullLogger<EnrichmentSourceBackfill>.Instance,
                Store,
                scopeFactory ?? BuildScopeFactory()));
        var handler = new DiscoverCommandHandler(
            logger ?? NullLogger<DiscoverCommandHandler>.Instance,
            Workspace,
            Store,
            engine,
            [new FakeEcosystemDiscoverer("nuget"), new FakeEcosystemDiscoverer("npm")],
            new TrackingReviewPresenter(prompt ?? new FakeTrackingReviewPrompt(), Store, Workspace),
            persistence);

        return await handler.RunAsync(
            new DiscoverOptions(prune, untrackAbsent, noEnrichment),
            filter ?? DiscoveryFilter.None,
            OutputContext.Text(output ?? new StringWriter(), error ?? new StringWriter())
                with
            { Format = format, Interactive = interactive },
            CancellationToken.None);
    }

    /// <summary>
    /// A real <see cref="EnrichmentSourceResolver"/> wired to fakes. With no discoverers it returns nothing, so the
    /// enrichment pass leaves each integration unstamped without touching the network.
    /// </summary>
    internal IServiceScopeFactory BuildScopeFactory(
        FakeEnrichmentProber? prober = null,
        params FakeEnrichmentDiscoverer[] discoverers)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new EnrichmentSourceResolver(
            discoverers,
            prober ?? new FakeEnrichmentProber(),
            new FakeKnownEnrichmentProvider(),
            NullLogger<EnrichmentSourceResolver>.Instance));
        var provider = services.BuildServiceProvider();
        _scopeProviders.Add(provider);
        return provider.GetRequiredService<IServiceScopeFactory>();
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

        public bool NoEnrichment { get; init; }

        public TextWriter? Error { get; init; }

        public ITrackingReviewPrompt? Prompt { get; init; }

        public IServiceScopeFactory? ScopeFactory { get; init; }

        public OutputFormat Format { get; init; } = OutputFormat.Text;

        public TextWriter? Output { get; init; }

        public ILogger<DiscoverCommandHandler>? Logger { get; init; }

        public bool Interactive { get; init; }
    }
}
