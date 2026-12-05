using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

/// <summary>What one scan logs about a stored version whose bag does not read as a JSON object.</summary>
public sealed class LocalScanStoreUnreadableBagTests : IDisposable
{
    private const string Version = "1.0.0";

    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task ExecuteScan_RestatingAnUnreadableStoredBag_TheStoreWarnsThreeTimes()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", Version));
        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(
            entry.Id, [new IntegrationVersion(Guid.NewGuid(), Version, releasedAt, "notes", "{not json")], [],
            CancellationToken.None);

        var logger = new CapturingLogger<IntegrationVersionStore>();
        var store = new LocalScanStore(
            _fixture.LocalStore,
            new IntegrationVersionStore(_fixture.Connection, logger),
            CreateCredentialResolver(_fixture.Workspace),
            new AmbientGitHubTokenReader(NullLogger.Instance, ghCliLookup: StubGhCli.None));
        var scanner = new FakeIntegrationScanner().WithRestatementCandidates(
            new VersionInfo(Version, releasedAt, """{"npm":{"isDeprecated":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new()
        {
            MetadataComparers = [new NpmVersionMetadataComparer()],
        })
            .ExecuteScanAsync(entry.Id);

        await Assert.That(logger.Warnings).IsEquivalentTo(
        [
            "Version metadata is not valid JSON; reading it as empty.",
            "Version metadata is not valid JSON; reading it as empty.",
            "Version metadata is not valid JSON; starting over and dropping the stored value.",
        ]).Because("only the store sees the stored text: the floor's and the restatement's lookups each read it, "
            + "and the restatement's write drops it");
    }
}
