using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class LocalScanStorePersistTests : IDisposable
{
    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_PersistsBoth_AndIsObservableViaGetters()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var latestKnownVersionId = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);
        var newVersion = new IntegrationVersion(
            Guid.NewGuid(),
            "8.5.0",
            new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            "Release notes here",
            "{\"origin\":\"registry\"}");
        var newTransition = new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = latestKnownVersionId,
            ToVersionId = newVersion.Id,
            HasBreakingChanges = false,
            Metadata = "{\"semver\":\"minor\"}",
        };

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            new[] { newVersion },
            new[] { newTransition },
            CancellationToken.None);

        var existingVersions = await _fixture.ScanStore.GetExistingVersionsAsync(
            entry.Id, new[] { "8.5.0" }, CancellationToken.None);
        await Assert.That(existingVersions).ContainsKey("8.5.0");
        await Assert.That(existingVersions["8.5.0"].Id).IsEqualTo(newVersion.Id);
        await Assert.That(existingVersions["8.5.0"].ReleaseNotes).IsEqualTo("Release notes here");

        var existingTransitions = await _fixture.ScanStore.GetExistingTransitionsAsync(
            entry.Id, new HashSet<Guid> { newVersion.Id }, CancellationToken.None);
        await Assert.That(existingTransitions).Count().IsEqualTo(1);
        await Assert.That(existingTransitions[0].FromVersionId).IsEqualTo(latestKnownVersionId);
        await Assert.That(existingTransitions[0].ToVersionId).IsEqualTo(newVersion.Id);

        var roundTrip = await _fixture.ScanStore.GetVersionByIdAsync(newVersion.Id, CancellationToken.None);
        await Assert.That(roundTrip).IsNotNull();
        await Assert.That(roundTrip!.Metadata).IsEqualTo("{\"origin\":\"registry\"}");
    }

    [Test]
    public async Task Restatements_OverAHistoryLargerThanOneBatch_AllLandInOneCall()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        const int count = 1200;
        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var versions = Enumerable.Range(0, count)
            .Select(i => new IntegrationVersion(
                Guid.NewGuid(), $"1.0.{i}", releasedAt, "notes",
                """{"npm":{"isDeprecated":false}}"""))
            .ToList();

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id, versions, [], CancellationToken.None);

        var looked = await _fixture.ScanStore.GetVersionMetadataAsync(
            entry.Id, [.. versions.Select(v => v.Version)], CancellationToken.None);
        await Assert.That(looked.Count).IsEqualTo(count)
            .Because("each version is one bound parameter and SQLite rejects a statement past its limit, and 1200 "
                + "is well over the 500-per-batch bound");

        var restatements = versions
            .Select(v => new VersionRestatement(
                v.Id, new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } }))
            .ToList();

        await _fixture.ScanStore.ApplyRestatementsAsync(entry.Id, restatements, CancellationToken.None);

        var first = await _fixture.ScanStore.GetVersionByIdAsync(versions[0].Id, CancellationToken.None);
        var last = await _fixture.ScanStore.GetVersionByIdAsync(versions[^1].Id, CancellationToken.None);
        await Assert.That(first!.Metadata).Contains("\"isDeprecated\":true");
        await Assert.That(last!.Metadata).Contains("\"isDeprecated\":true");
    }

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_ARestatement_ChangesMetadataAndNothingElse()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "4.17.21"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var stored = new IntegrationVersion(
            Guid.NewGuid(), "4.17.21", releasedAt, "the original notes",
            """{"npm":{"isDeprecated":false,"license":"MIT"}}""");

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id, [stored], [], CancellationToken.None);

        await _fixture.ScanStore.ApplyRestatementsAsync(
            entry.Id,
            [
                new VersionRestatement(
                    stored.Id,
                    new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } }),
            ],
            CancellationToken.None);

        var restated = await _fixture.ScanStore.GetVersionByIdAsync(stored.Id, CancellationToken.None);
        await Assert.That(restated!.ReleaseNotes).IsEqualTo("the original notes")
            .Because("the version upsert replaces release_notes whole, so a restatement through it would blank the notes");
        await Assert.That(restated.ReleasedAt).IsEqualTo(releasedAt);

        var npm = JsonNode.Parse(restated.Metadata!)!["npm"]!;
        await Assert.That(npm["isDeprecated"]!.GetValue<bool>()).IsTrue();
        await Assert.That(npm["license"]!.GetValue<string>()).IsEqualTo("MIT");
    }

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_TwoStoresSameWorkspace_PersistDistinctIntegrationsConcurrently()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var first = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.0.0"));
        var second = await _fixture.SaveAsync(NewEntry("nuget", "Serilog", "3.0.0"));

        var storeA = new LocalScanStore(_fixture.LocalStore, _fixture.Versions, CreateCredentialResolver(_fixture.Workspace), new AmbientGitHubTokenReader(NullLogger.Instance, ghCliLookup: StubGhCli.None));
        var storeB = new LocalScanStore(_fixture.LocalStore, _fixture.Versions, CreateCredentialResolver(_fixture.Workspace), new AmbientGitHubTokenReader(NullLogger.Instance, ghCliLookup: StubGhCli.None));

        await Task.WhenAll(
            ScanAndPersistAsync(storeA, first.Id, "8.1.0"),
            ScanAndPersistAsync(storeB, second.Id, "3.1.0"));

        var firstVersions = await _fixture.ScanStore.GetExistingVersionsAsync(
            first.Id, new[] { "8.1.0", "3.1.0" }, CancellationToken.None);
        await Assert.That(firstVersions).ContainsKey("8.1.0");
        await Assert.That(firstVersions.ContainsKey("3.1.0")).IsFalse();

        var secondVersions = await _fixture.ScanStore.GetExistingVersionsAsync(
            second.Id, new[] { "8.1.0", "3.1.0" }, CancellationToken.None);
        await Assert.That(secondVersions).ContainsKey("3.1.0");
        await Assert.That(secondVersions.ContainsKey("8.1.0")).IsFalse();
    }

    private static async Task ScanAndPersistAsync(LocalScanStore store, Guid integrationId, string newVersionString)
    {
        await store.LoadScanTargetAsync(integrationId, CancellationToken.None);
        var latestKnownVersionId = await store.GetOrCreateVersionIdAsync(integrationId, null, CancellationToken.None);

        var version = new IntegrationVersion(
            Guid.NewGuid(),
            newVersionString,
            new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            "notes",
            null);
        var transition = new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = latestKnownVersionId,
            ToVersionId = version.Id,
            HasBreakingChanges = false,
            Metadata = null,
        };

        await store.PersistVersionsAndTransitionsAsync(
            integrationId, new[] { version }, new[] { transition }, CancellationToken.None);
    }

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_UnspecifiedReleasedAt_Throws()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var version = new IntegrationVersion(
            Guid.NewGuid(),
            "8.5.0",
            new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Unspecified),
            string.Empty,
            null);

        await Assert.That(async () => await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
                entry.Id,
                [version],
                Array.Empty<VersionTransition>(),
                CancellationToken.None))
            .Throws<ArgumentException>()
            .Because("reading an Unspecified DateTime as UTC would shift a local time by the machine's offset");
    }

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_LocalReleasedAt_ConvertsToUtc()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var local = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Local);
        var version = new IntegrationVersion(Guid.NewGuid(), "8.5.0", local, string.Empty, null);

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [version],
            Array.Empty<VersionTransition>(),
            CancellationToken.None);

        var roundTrip = await _fixture.ScanStore.GetVersionByIdAsync(version.Id, CancellationToken.None);
        await Assert.That(roundTrip!.ReleasedAt).IsEqualTo(local.ToUniversalTime());
    }
}
