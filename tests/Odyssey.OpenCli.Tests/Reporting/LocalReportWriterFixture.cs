using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>A temp workspace and the stores a <see cref="LocalReportWriter"/> writes through.</summary>
internal sealed class LocalReportWriterFixture : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-report");

    public LocalReportWriterFixture()
    {
        _temp.Workspace.EnsureCreated();
        Connection = new SqliteWorkspaceConnection(_temp.Workspace);
        LocalStore = new SqliteLocalStore(Connection);
        Reports = new ChangeReportStore(Connection);
        Versions = new IntegrationVersionStore(Connection, NullLogger<IntegrationVersionStore>.Instance);
    }

    public SqliteWorkspaceConnection Connection { get; }

    public SqliteLocalStore LocalStore { get; }

    public ChangeReportStore Reports { get; }

    public IntegrationVersionStore Versions { get; }

    public FakePrereleaseNotesReader PrereleaseNotes { get; } = new();

    public FakeCompareLinkFinder CompareLinks { get; } = new();

    public FakePublicApiComparer PublicApis { get; } = new();

    /// <summary>What a guide lookup fails with. By default no test may send one.</summary>
    public Exception GuideLookupError { get; set; } = new InvalidOperationException("a report test sent a guide lookup");

    public IReportGenerator Generator { get; } =
        new RuleBasedReportGenerator(NullLogger<RuleBasedReportGenerator>.Instance, []);

    public void Dispose() => _temp.Dispose();

    public async Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, string manifestPath, bool isFrozen = false, string? resolvedFeedUrl = null)
    {
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        var entry = new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = version,
            ResolvedFeedUrl = resolvedFeedUrl ?? DefaultPublicFeed(ecosystem),
            DiscoveredAt = now,
            UpdatedAt = now,
        };
        var stored = await LocalStore.UpsertIntegrationAsync(entry, CancellationToken.None);
        await LocalStore.ReplaceOccurrencesAsync(stored.Id,
            [new OccurrenceRecord { IntegrationId = stored.Id, ManifestPath = manifestPath, ResolvedVersion = version, IsFrozen = isFrozen }],
            CancellationToken.None);
        return stored;
    }

    /// <summary>A row an earlier scan left behind, with the minimum content a render needs.</summary>
    public Task SeedRowAsync(InventoryEntry entry, string from, string to, bool suppressed = false, bool advisory = false) =>
        Reports.UpsertAsync(new ChangeReportRecord
        {
            IntegrationId = entry.Id,
            Ecosystem = entry.Ecosystem,
            Identifier = entry.Identifier,
            FromVersion = from,
            ToVersion = to,
            IsSuppressed = suppressed,
            FreezeNote = suppressed ? "held" : string.Empty,
            GeneratedAt = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("stale", Severity.Low, new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                advisory ? [new SecurityAdvisory("GHSA-stale", "HIGH", null, "stale", "", "")] : []),
        }, [], CancellationToken.None);

    public TransitivePackageStore OtherVersions => new(Connection, BuiltInEcosystems.Facts);

    public Task<IReadOnlyList<ChangeReportRecord>> RowsAsync(Guid integrationId) =>
        Reports.ListAsync(integrationId, CancellationToken.None);

    public LocalReportWriter CreateWriter(
        ISecurityAdvisoryProvider advisoryProvider,
        IReportGenerator? generator = null,
        ILogger<IntegrationAdvisoryCheck>? advisoryLogger = null)
    {
        var advisories = new IntegrationAdvisoryCheck(
            AdvisoriesFrom(advisoryProvider), advisoryLogger ?? NullLogger<IntegrationAdvisoryCheck>.Instance);
        var reader = new ReportInputsReader(LocalStore, OtherVersions, Reports, Versions, advisories, Comparers);
        var logger = NullLogger<LocalReportWriter>.Instance;
        var publicApi = new PublicApiLookup([PublicApis], new PublicApiStore(Connection), NullLogger<PublicApiLookup>.Instance);
        var facts = new UpdateFactsLookup(OfflineMigrationGuides(), CompareLinks, publicApi, new PrereleaseNotesLookup(PrereleaseNotes));
        var updates = new UpdateReportWriter(reader, Reports, generator ?? Generator, facts, logger);
        return new LocalReportWriter(Reports, updates, reader, logger);
    }

    /// <summary>Guides from the store alone: a seeded package has no GitHub source, so no lookup is sent.</summary>
    private MigrationGuideLookup OfflineMigrationGuides()
    {
        var github = new SingleClientHttpClientFactory(
            new HttpClient(new ThrowingHandler(GuideLookupError)));
        var finder = new MigrationGuideFinder(github, NullLogger<MigrationGuideFinder>.Instance);
        return new MigrationGuideLookup(
            LocalStore, new MigrationGuideStore(Connection), finder, new AmbientGitHubTokenReader(NullLogger.Instance, _ => null, _ => Task.FromResult<string?>(null)),
            TimeProvider.System);
    }

    /// <summary>Stores <paramref name="version"/> with an npm bag stating whether the registry deprecated it.</summary>
    public async Task StoreNpmVersionAsync(Guid integrationId, string version, string? deprecated)
    {
        var bag = new JsonObject
        {
            ["npm"] = new JsonObject { ["isDeprecated"] = deprecated is not null, ["deprecationMessage"] = deprecated },
        };
        var held = await Versions.GetExistingVersionsAsync(integrationId, [version], CancellationToken.None);

        if (held.TryGetValue(version, out var row))
        {
            await Versions.ApplyRestatementsAsync(integrationId, [new VersionRestatement(row.Id, bag)], CancellationToken.None);
        }
        else
        {
            await Versions.PersistVersionsAndTransitionsAsync(
                integrationId,
                [new IntegrationVersion(Guid.CreateVersion7(), version, DateTime.UtcNow, string.Empty, bag.ToJsonString())],
                [],
                CancellationToken.None);
        }
    }
}
