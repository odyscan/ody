using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Generators;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

internal sealed class ScanCommandHandlerFixture : IDisposable
{
    internal const string TrustedFeedHost = "trusted-feed.test";

    private readonly TempWorkspace _temp;
    private readonly ServiceProvider _provider;
    private readonly ScanCommandHandler _handler;

    internal string RepoRoot { get; }
    internal OdysseyWorkspace Workspace { get; }
    internal SqliteLocalStore LocalStore { get; }
    internal ChangeReportStore ChangeReports { get; }
    internal TransitivePackageStore TransitivePackages { get; }
    internal IntegrationVersionStore Versions { get; }
    /// <summary>Records the advisory pre-pass's queries and answers none, so scans never reach OSV.</summary>
    internal Advisories.Fakes.StubOsvAdvisoryClient Osv { get; } = new();
    internal FakeIntegrationScanner Scanner { get; }
    /// <summary>Set with <see cref="EnrichmentProber"/> before InvokeAsync; empty, the backfill does nothing.</summary>
    internal FakeEnrichmentDiscoverer EnrichmentDiscoverer { get; } = new("nuget");
    internal FakeEnrichmentProber EnrichmentProber { get; } = new();

    /// <summary>
    /// One connection behind every store, as <c>AddOpenCliStore</c> wires them. Only <see cref="TrustedFeedHost"/> is
    /// allowlisted, so every other feed resolves anonymously or is refused as the repository's own config. No
    /// <c>GITHUB_TOKEN</c> is set, so enrichment sources stay anonymous, and no advisory lookup reaches OSV.
    /// </summary>
    public ScanCommandHandlerFixture(AdvisoryLookup? storedAdvisories = null)
    {
        _temp = TempWorkspace.Create("odyssey-scan");
        RepoRoot = _temp.Root;
        Workspace = _temp.Workspace;
        Workspace.EnsureCreated();
        var connection = new SqliteWorkspaceConnection(Workspace);
        LocalStore = new SqliteLocalStore(connection);
        ChangeReports = new ChangeReportStore(connection);
        TransitivePackages = new TransitivePackageStore(connection, BuiltInEcosystems.Facts);
        Scanner = new FakeIntegrationScanner();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Workspace);
        services.AddSingleton<ILocalStore>(LocalStore);
        services.AddSingleton(ChangeReports);
        services.AddSingleton(TransitivePackages);
        services.AddSingleton(new AdvisoryStore(connection));
        services.AddSingleton<IFileSystem, RealFileSystem>();
        services.AddSingleton(CredentialHostAllowlist.Parse([TrustedFeedHost]));
        services.AddCredentialTrustPolicy();
        services.AddSingleton<IFeedCredentialReader, NuGetCredentialReader>();
        services.AddSingleton<IFeedCredentialReader, NpmCredentialReader>();
        services.AddSingleton<FeedCredentialResolver>();
        services.AddSingleton(new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: StubEnvironment.With(), ghCliLookup: StubGhCli.None));
        Versions = new IntegrationVersionStore(connection, NullLogger<IntegrationVersionStore>.Instance);
        services.AddSingleton(Versions);
        services.AddScoped<IScanStore, LocalScanStore>();
        services.AddSingleton<IReportGenerator, RuleBasedReportGenerator>();
        services.AddSingleton<ISecurityAdvisoryProvider>(
            new Reporting.FakeSecurityAdvisoryProvider(storedAdvisories ?? AdvisoryLookup.Clean));
        services.AddSingleton<Orchestration.Advisories.IOsvAdvisoryClient>(Osv);
        services.AddScoped<OpenCli.Advisories.AdvisoryScanPass>();
        services.AddSingleton<OpenCli.Advisories.OsvAdvisoryGate>();
        services.AddSingleton(BuiltInEcosystems.Facts);
        services.AddSingleton<IntegrationAdvisoryCheck>();
        services.AddSingleton<ReportInputsReader>();
        services.AddSingleton(new MigrationGuideLookup(
            LocalStore,
            new MigrationGuideStore(connection),
            new MigrationGuideFinder(
                new SingleClientHttpClientFactory(new HttpClient(new ThrowingHandler(new HttpRequestException("no network in scan tests")))),
                NullLogger<MigrationGuideFinder>.Instance),
            new AmbientGitHubTokenReader(NullLogger.Instance, _ => null, _ => Task.FromResult<string?>(null)),
            TimeProvider.System));
        services.AddSingleton<IPrereleaseNotesReader>(new Reporting.FakePrereleaseNotesReader());
        services.AddSingleton<PrereleaseNotesLookup>();
        services.AddSingleton<ICompareLinkFinder>(new Reporting.FakeCompareLinkFinder());
        services.AddSingleton(new PublicApiStore(connection));
        services.AddSingleton<PublicApiLookup>();
        services.AddSingleton<UpdateFactsLookup>();
        services.AddSingleton<UpdateReportWriter>();
        services.AddSingleton<IReportWriter, LocalReportWriter>();
        services.AddSingleton<IIntegrationScanner>(Scanner);
        services.AddScanPipeline();
        services.AddScoped(sp => new EnrichmentSourceResolver(
            [EnrichmentDiscoverer],
            EnrichmentProber,
            new FakeKnownEnrichmentProvider(),
            sp.GetRequiredService<ILogger<EnrichmentSourceResolver>>()));
        services.AddSingleton<EnrichmentSourceBackfill>();
        services.AddSingleton<ReportPruner>();
        services.AddSingleton<TransitiveReportPass>();
        services.AddSingleton<IEcosystemDiscoverer>(new FakeEcosystemDiscoverer("nuget"));
        services.AddSingleton<IEcosystemDiscoverer>(new FakeEcosystemDiscoverer("npm"));
        services.AddSingleton<TrackedIntegrationScan>();
        services.AddSingleton<ScanCommandHandler>();

        _provider = services.BuildServiceProvider();
        _handler = _provider.GetRequiredService<ScanCommandHandler>();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _temp.Dispose();
    }

    internal ScanCommandHandler Handler => _handler;

    internal async Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await _handler.RunAsync(
            noEnrichment, filter ?? DiscoveryFilter.None, OutputContext.Text(stdout, stderr) with { Format = format }, CancellationToken.None);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    /// <summary>Raw SQL against the workspace database, for tests that make the store fail one step.</summary>
    internal async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    internal async Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json")
    {
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        return await LocalStore.UpsertIntegrationAsync(new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = version,
            DiscoveredAt = now,
            UpdatedAt = now,
            IsTracked = tracked,
            ResolvedFeedUrl = feedUrl,
        }, CancellationToken.None);
    }

    internal static VersionDelta NewDelta(string version, DateTime releaseDate) =>
        new(
            version,
            releaseDate,
            new[] { new VersionEnrichment(ScanSourceType.NuGet, $"Notes for {version}.") },
            Metadata: null);

    internal Task<IReadOnlyList<ChangeReportRecord>> ReportsAsync() =>
        ChangeReports.ListAsync(CancellationToken.None);
}
