using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Store;

internal sealed class LocalScanStoreFixture : IDisposable
{
    /// <summary>
    /// With no config files every feed resolves to <see cref="AuthCredential.None"/>. The temp repository is
    /// untrusted, so a test that writes a config there allowlists the feed host.
    /// </summary>
    internal static readonly CredentialHostAllowlist Allowlist =
        CredentialHostAllowlist.Parse(["nuget.acme.internal", "npm.acme.internal"]);

    public LocalScanStoreFixture()
    {
        Connection = new SqliteWorkspaceConnection(Workspace);
        LocalStore = new SqliteLocalStore(Connection);
        Versions = new IntegrationVersionStore(Connection, NullLogger<IntegrationVersionStore>.Instance);
        ScanStore = new LocalScanStore(
            LocalStore, Versions, CreateCredentialResolver(Workspace), new AmbientGitHubTokenReader(NullLogger.Instance, ghCliLookup: StubGhCli.None));
    }

    public TempWorkspace Temp { get; } = TempWorkspace.Create("odyssey-scanstore");

    public string RepoRoot => Temp.Root;

    public OdysseyWorkspace Workspace => Temp.Workspace;

    /// <summary>The one connection behind every store, as AddOpenCliStore wires them.</summary>
    public SqliteWorkspaceConnection Connection { get; }

    public SqliteLocalStore LocalStore { get; }

    public IntegrationVersionStore Versions { get; }

    public LocalScanStore ScanStore { get; }

    public async Task<InventoryEntry> SaveAsync(InventoryEntry entry) =>
        await LocalStore.UpsertIntegrationAsync(entry, CancellationToken.None);

    public void Dispose() => Temp.Dispose();

    internal static FeedCredentialResolver CreateCredentialResolver(OdysseyWorkspace workspace)
    {
        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(Allowlist);
        return new FeedCredentialResolver(
            workspace,
            [
                new NuGetCredentialReader(fileSystem, trustPolicy, NullLogger<NuGetCredentialReader>.Instance),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);
    }

    internal static InventoryEntry NewEntry(
        string ecosystem, string name, string? version, string feedUrl = "https://feed.test/v3/index.json")
    {
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        return new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = version,
            DiscoveredAt = now,
            UpdatedAt = now,
            ResolvedFeedUrl = feedUrl,
        };
    }
}
