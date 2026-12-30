using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using DiscoveryResult = Odyssey.Abstractions.Discovery.DiscoveryResult;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class EcosystemDiscovererBaseTests
{
    private static readonly ActivitySource Source = new("Odyssey.Abstractions.Tests");

    private static FakeDiscoveryFileProvider EmptyProvider() => new(new Dictionary<string, string>());

    [Test]
    public async Task DiscoverAsync_WithoutEnrichOverride_ReturnsConsolidationUnchanged()
    {
        var discoverer = new PlainDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        var result = await discoverer.DiscoverAsync(["package.json"], EmptyProvider());

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("react");
        await Assert.That(result.Integrations[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_EnrichOverride_ReceivesConsolidatedAndSnapshots()
    {
        var declaration = Decl("react", null, "package.json", constraint: "^18.0.0");
        var snapshot = Decl("react", "18.3.1", "package-lock.json");
        var discoverer = new EnrichingDiscoverer(
        [
            DeclarationDiscoverer("package.json", declaration),
            SnapshotDiscoverer("package-lock.json", snapshot),
        ]);

        await discoverer.DiscoverAsync(["package.json", "package-lock.json"], EmptyProvider());

        await Assert.That(discoverer.SeenConsolidated!).Count().IsEqualTo(1);
        await Assert.That(discoverer.SeenConsolidated![0].Identifier).IsEqualTo("react");
        await Assert.That(discoverer.SeenSnapshots!).Count().IsEqualTo(1);
        await Assert.That(discoverer.SeenSnapshots![0].SourceFilePath).IsEqualTo("package-lock.json");
    }

    [Test]
    public async Task DiscoverAsync_EnrichOverride_ResultIsWhatTheHookReturns()
    {
        var discoverer = new EnrichingDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        var result = await discoverer.DiscoverAsync(["package.json"], EmptyProvider());

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Metadata).IsNotNull();
        await Assert.That(result.Integrations[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_EnvironmentContextFile_ReachesEnrichAsContextNotIntegration()
    {
        var discoverer = new EnrichingDiscoverer(
        [
            DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json")),
            EnvironmentContextDiscoverer(".nvmrc", "20"),
        ]);

        await discoverer.DiscoverAsync(["package.json", ".nvmrc"], EmptyProvider());

        await Assert.That(discoverer.SeenConsolidated!).Count().IsEqualTo(1)
            .Because("the .nvmrc lands in the environment contexts, not the consolidated integrations");
        await Assert.That(discoverer.SeenEnvironmentContexts!).Count().IsEqualTo(1);
        await Assert.That(discoverer.SeenEnvironmentContexts![0].FilePath).IsEqualTo(".nvmrc");
        await Assert.That(discoverer.SeenEnvironmentContexts![0].Value).IsEqualTo("20");
    }

    [Test]
    public async Task DiscoverAsync_EmptyEnvironmentContextFile_ContributesNothing()
    {
        var discoverer = new EnrichingDiscoverer(
        [
            DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json")),
            EnvironmentContextDiscoverer(".nvmrc", value: null),
        ]);

        await discoverer.DiscoverAsync(["package.json", ".nvmrc"], EmptyProvider());

        await Assert.That(discoverer.SeenEnvironmentContexts!).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_EnrichOverrideThrows_DegradesToUnenrichedResults()
    {
        var discoverer = new ThrowingEnrichingDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        var result = await discoverer.DiscoverAsync(["package.json"], EmptyProvider());

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("react");
        await Assert.That(result.Integrations[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_LockRowsNoIntegrationCovers_AreTheTransitivePackages()
    {
        var discoverer = new PlainDiscoverer(
        [
            DeclarationDiscoverer("package.json", Decl("react", null, "package.json", constraint: "^18.0.0")),
            SnapshotDiscoverer("package-lock.json",
                Decl("react", "18.3.1", "package-lock.json"), Decl("loose-envify", "1.4.0", "package-lock.json")),
        ]);

        var result = await discoverer.DiscoverAsync(["package.json", "package-lock.json"], EmptyProvider());

        await Assert.That(result.HasLockFile).IsTrue();
        await Assert.That(result.TransitivePackages.Select(p => $"{p.Identifier}@{p.Version}")).IsEquivalentTo(["loose-envify@1.4.0"]);
    }

    [Test]
    public async Task DiscoverAsync_NoLockFile_SaysSo()
    {
        var discoverer = new PlainDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        var result = await discoverer.DiscoverAsync(["package.json"], EmptyProvider());

        await Assert.That(result.HasLockFile).IsFalse();
        await Assert.That(result.TransitivePackages).IsEmpty();
        await Assert.That(result.LockFileFailed).IsFalse();
        await Assert.That(result.ManifestFailed).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_LockFileThatResolvesNothing_IsStillALockFile()
    {
        var discoverer = new PlainDiscoverer([SnapshotDiscoverer("packages.lock.json")]);

        var result = await discoverer.DiscoverAsync(["packages.lock.json"], EmptyProvider());

        await Assert.That(result.HasLockFile).IsTrue()
            .Because("NuGet's packages.lock.json emits no presence row, so an empty lock must count by the file itself");
        await Assert.That(result.TransitivePackages).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_LockFileThatFailedToParse_SaysSo()
    {
        var discoverer = new PlainDiscoverer(
        [
            new FakeFileDiscoverer("package-lock.json", ManifestRole.ResolutionSnapshot, [], parseFailed: true),
            SnapshotDiscoverer("yarn.lock", Decl("debug", "4.3.4", "yarn.lock")),
        ]);

        var result = await discoverer.DiscoverAsync(["package-lock.json", "yarn.lock"], EmptyProvider());

        await Assert.That(result.LockFileFailed).IsTrue();
        await Assert.That(result.ManifestFailed).IsFalse();
        await Assert.That(result.TransitivePackages.Select(p => p.Identifier)).IsEquivalentTo(["debug"]);
    }

    [Test]
    public async Task DiscoverAsync_ManifestThatFailedToParse_SaysSo()
    {
        var discoverer = new PlainDiscoverer(
        [
            new FakeFileDiscoverer("package.json", ManifestRole.DeclarationManifest, [], parseFailed: true),
            SnapshotDiscoverer("package-lock.json", Decl("debug", "4.3.4", "package-lock.json")),
        ]);

        var result = await discoverer.DiscoverAsync(["package.json", "package-lock.json"], EmptyProvider());

        await Assert.That(result.ManifestFailed).IsTrue();
        await Assert.That(result.LockFileFailed).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_LockFileThatCouldNotBeRead_SaysSo()
    {
        var discoverer = new PlainDiscoverer(
            [SnapshotDiscoverer("package-lock.json", Decl("debug", "4.3.4", "package-lock.json"))]);

        var result = await discoverer.DiscoverAsync(["package-lock.json"], new UnreadableProvider());

        await Assert.That(result.LockFileFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_ManifestThatCouldNotBeRead_IsAManifestFailureNotALockFailure()
    {
        var discoverer = new PlainDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        var result = await discoverer.DiscoverAsync(["package.json"], new UnreadableProvider());

        await Assert.That(result.ManifestFailed).IsTrue();
        await Assert.That(result.LockFileFailed).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_TwoLockFilesThatFailedToParse_StillSaysSo()
    {
        var discoverer = new PlainDiscoverer(
        [
            new FakeFileDiscoverer("package-lock.json", ManifestRole.ResolutionSnapshot, [], parseFailed: true),
            new FakeFileDiscoverer("yarn.lock", ManifestRole.ResolutionSnapshot, [], parseFailed: true),
        ]);

        var result = await discoverer.DiscoverAsync(["package-lock.json", "yarn.lock"], EmptyProvider());

        await Assert.That(result.LockFileFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_TwoManifestsThatFailedToParse_StillSaysSo()
    {
        var discoverer = new PlainDiscoverer(
            [new FakeFileDiscoverer("package.json", ManifestRole.DeclarationManifest, [], parseFailed: true)]);

        var result = await discoverer.DiscoverAsync(
            ["packages/a/package.json", "packages/b/package.json"], EmptyProvider());

        await Assert.That(result.ManifestFailed).IsTrue();
        await Assert.That(result.FailedManifests).IsEquivalentTo(["packages/a/package.json", "packages/b/package.json"]);
    }

    [Test]
    public async Task DiscoverAsync_WithACancelledToken_Throws()
    {
        var discoverer = new PlainDiscoverer(
            [DeclarationDiscoverer("package.json", Decl("react", "18.3.1", "package.json"))]);

        await Assert.That(async () =>
                await discoverer.DiscoverAsync(["package.json"], EmptyProvider(), new CancellationToken(canceled: true)))
            .Throws<OperationCanceledException>()
            .Because("the provider and discoverer here ignore the token, so only the base's own check can stop the walk");
    }

    private static DiscoveredIntegration Decl(
        string name, string? version, string manifest, string? constraint = null) =>
        new(name, version, "npm", string.Empty, manifest, constraint);

    private static FakeFileDiscoverer DeclarationDiscoverer(string fileName, params DiscoveredIntegration[] integrations) =>
        new(fileName, ManifestRole.DeclarationManifest, integrations);

    private static FakeFileDiscoverer SnapshotDiscoverer(string fileName, params DiscoveredIntegration[] integrations) =>
        new(fileName, ManifestRole.ResolutionSnapshot, integrations);

    private static FakeEnvironmentContextDiscoverer EnvironmentContextDiscoverer(string fileName, string? value) =>
        new(fileName, value);

    private sealed class PlainDiscoverer(IEnumerable<IProjectFileDiscoverer> discoverers)
        : EcosystemDiscovererBase(discoverers, Source, "test.discover", NullLogger.Instance)
    {
        public override string Ecosystem => "npm";
    }

    private sealed class EnrichingDiscoverer(IEnumerable<IProjectFileDiscoverer> discoverers)
        : EcosystemDiscovererBase(discoverers, Source, "test.discover", NullLogger.Instance)
    {
        public IReadOnlyList<ConsolidatedIntegration>? SeenConsolidated { get; private set; }
        public IReadOnlyList<DiscoveredIntegration>? SeenSnapshots { get; private set; }
        public IReadOnlyList<EnvironmentContextFile>? SeenEnvironmentContexts { get; private set; }

        public override string Ecosystem => "npm";

        protected override IReadOnlyList<ConsolidatedIntegration> EnrichConsolidated(
            IReadOnlyList<ConsolidatedIntegration> consolidated,
            IReadOnlyList<DiscoveredIntegration> snapshots,
            IReadOnlyList<EnvironmentContextFile> environmentContexts)
        {
            SeenConsolidated = consolidated;
            SeenSnapshots = snapshots;
            SeenEnvironmentContexts = environmentContexts;
            return consolidated
                .Select(c => c with
                {
                    Metadata = new JsonObject { ["npm"] = new JsonObject { ["lockFileType"] = "npm" } }
                })
                .ToList();
        }
    }

    private sealed class ThrowingEnrichingDiscoverer(IEnumerable<IProjectFileDiscoverer> discoverers)
        : EcosystemDiscovererBase(discoverers, Source, "test.discover", NullLogger.Instance)
    {
        public override string Ecosystem => "npm";

        protected override IReadOnlyList<ConsolidatedIntegration> EnrichConsolidated(
            IReadOnlyList<ConsolidatedIntegration> consolidated,
            IReadOnlyList<DiscoveredIntegration> snapshots,
            IReadOnlyList<EnvironmentContextFile> environmentContexts) =>
            throw new InvalidOperationException("enrichment blew up");
    }

    private sealed class FakeEnvironmentContextDiscoverer(string fileName, string? value) : IProjectFileDiscoverer
    {
        public ManifestRole Role => ManifestRole.EnvironmentContext;

        public bool CanHandle(string filePath) =>
            string.Equals(Path.GetFileName(filePath), fileName, StringComparison.OrdinalIgnoreCase);

        public Task<DiscoveryResult> DiscoverAsync(string fileContent, string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(value is null
                ? DiscoveryResult.Empty
                : DiscoveryResult.ForEnvironmentContext(value));
    }

    private sealed class FakeFileDiscoverer(
        string fileName, ManifestRole role, IReadOnlyList<DiscoveredIntegration> integrations, bool parseFailed = false)
        : IProjectFileDiscoverer
    {
        public ManifestRole Role => role;

        public bool CanHandle(string filePath) =>
            string.Equals(Path.GetFileName(filePath), fileName, StringComparison.OrdinalIgnoreCase);

        public Task<DiscoveryResult> DiscoverAsync(string fileContent, string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(new DiscoveryResult(integrations, IsSupported: true, ParseFailed: parseFailed));
    }

    private sealed class UnreadableProvider : IDiscoveryFileProvider
    {
        public Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default) =>
            throw new IOException("locked by another process");

        public string GetRelativePath(string fileKey) => fileKey;
    }
}
