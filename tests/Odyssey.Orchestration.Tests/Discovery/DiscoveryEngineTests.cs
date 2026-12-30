using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Providers;
using Odyssey.Orchestration.Discovery.Services;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class DiscoveryEngineTests
{
    [Test]
    public async Task DiscoverAsync_EnumeratesOnce_AndInvokesEachEcosystemDiscovererWithTheSharedFileSet()
    {
        var provider = new CountingProvider(["a.csproj", "package.json"]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Polly")]);
        var npm = new FakeEcosystemDiscoverer("npm", [Integration("npm", "react")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget, npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(provider.EnumerateCallCount).IsEqualTo(1);
        await Assert.That(nuget.InvocationCount).IsEqualTo(1);
        await Assert.That(npm.InvocationCount).IsEqualTo(1);
        await Assert.That(nuget.ReceivedFiles).IsEquivalentTo(["a.csproj", "package.json"]);
        await Assert.That(result.Integrations).Count().IsEqualTo(2);
    }

    [Test]
    public async Task DiscoverAsync_PreservesEcosystem_AndOrdersByEcosystemThenName()
    {
        var provider = new CountingProvider([]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Serilog")]);
        var npm = new FakeEcosystemDiscoverer("npm", [Integration("npm", "zod"), Integration("npm", "axios")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget, npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.Integrations.Select(i => (i.Ecosystem, i.Identifier)))
            .IsEquivalentTo([("npm", "axios"), ("npm", "zod"), ("nuget", "Serilog")], CollectionOrdering.Matching)
            .Because("the nuget discoverer is registered first, so the order must come from the engine");
    }

    [Test]
    public async Task DiscoverAsync_OrdersTransitivePackagesByEcosystemThenNameThenVersion()
    {
        var provider = new CountingProvider([]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [], [Transitive("nuget", "Polly")]);
        var npm = new FakeEcosystemDiscoverer(
            "npm", [], [Transitive("npm", "minimist", "2.0.0"), Transitive("npm", "minimist", "1.0.0"), Transitive("npm", "debug")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget, npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.TransitivePackages.Select(p => (p.Ecosystem, p.Identifier, p.Version)))
            .IsEquivalentTo(
            [
                ("npm", "debug", "1.0.0"),
                ("npm", "minimist", "1.0.0"),
                ("npm", "minimist", "2.0.0"),
                ("nuget", "Polly", "1.0.0"),
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task DiscoverAsync_CancelledBetweenDiscoverers_StopsBeforeTheNext()
    {
        using var cts = new CancellationTokenSource();
        var first = new FakeEcosystemDiscoverer("npm", [], onDiscover: cts.Cancel);
        var second = new FakeEcosystemDiscoverer("nuget", []);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, new CountingProvider([]))],
            [first, second],
            NullLogger<DiscoveryEngine>.Instance);

        await Assert.That(async () => await engine.DiscoverAsync(new DiscoveryRequest { Source = "." }, cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(second.InvocationCount).IsEqualTo(0);
    }

    [Test]
    public async Task DiscoverAsync_GathersEachEcosystemsTransitivePackagesAndLockFiles()
    {
        var provider = new CountingProvider([]);
        var npm = new FakeEcosystemDiscoverer(
            "npm", [], [Transitive("npm", "minimist"), Transitive("npm", "debug")], hasLockFile: true);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Polly")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [npm, nuget],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.TransitivePackages.Select(p => p.Identifier)).IsEquivalentTo(["debug", "minimist"], CollectionOrdering.Matching);
        await Assert.That(result.LockedEcosystems).IsEquivalentTo(["npm"]);
        await Assert.That(result.FailedLockEcosystems).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_NamesTheEcosystemsWhoseLockFileFailed()
    {
        var provider = new CountingProvider([]);
        var npm = new FakeEcosystemDiscoverer("npm", [], hasLockFile: true, lockFileFailed: true);
        var nuget = new FakeEcosystemDiscoverer("nuget", [], hasLockFile: true);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [npm, nuget],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.FailedLockEcosystems).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task DiscoverAsync_NamesTheEcosystemsWhoseManifestFailed()
    {
        var provider = new CountingProvider([]);
        var npm = new FakeEcosystemDiscoverer("npm", [], failedManifests: ["package.json"]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Polly")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [npm, nuget],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.FailedManifestEcosystems).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task DiscoverAsync_IdentifierFilter_ScopesTransitivePackagesToo()
    {
        var provider = new CountingProvider([]);
        var npm = new FakeEcosystemDiscoverer(
            "npm", [], [Transitive("npm", "minimist"), Transitive("npm", "debug")], hasLockFile: true);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest
        {
            Source = ".",
            Filter = new DiscoveryFilter([], "mini*"),
        });

        await Assert.That(result.TransitivePackages.Select(p => p.Identifier)).IsEquivalentTo(["minimist"]);
    }

    [Test]
    public async Task DiscoverAsync_EcosystemFilter_SkipsOutOfScopeDiscoverer()
    {
        var provider = new CountingProvider(["a.csproj", "package.json"]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Polly")]);
        var npm = new FakeEcosystemDiscoverer("npm", [Integration("npm", "react")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget, npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest
        {
            Source = ".",
            Filter = new DiscoveryFilter(["npm"], null),
        });

        await Assert.That(nuget.InvocationCount).IsEqualTo(0);
        await Assert.That(npm.InvocationCount).IsEqualTo(1);
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["react"]);
    }

    [Test]
    public async Task DiscoverAsync_NameFilter_DropsOutOfScopeNamesFromResult()
    {
        var provider = new CountingProvider([]);
        var nuget = new FakeEcosystemDiscoverer("nuget",
            [Integration("nuget", "Microsoft.Extensions.Http"), Integration("nuget", "Serilog")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest
        {
            Source = ".",
            Filter = new DiscoveryFilter([], "microsoft.*"),
        });

        await Assert.That(nuget.InvocationCount).IsEqualTo(1)
            .Because("the name filter applies after consolidation");
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["Microsoft.Extensions.Http"]);
    }

    [Test]
    public async Task DiscoverAsync_NullFilter_DiscoversEverything()
    {
        var provider = new CountingProvider([]);
        var nuget = new FakeEcosystemDiscoverer("nuget", [Integration("nuget", "Polly")]);
        var npm = new FakeEcosystemDiscoverer("npm", [Integration("npm", "react")]);
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, provider)],
            [nuget, npm],
            NullLogger<DiscoveryEngine>.Instance);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = ".", Filter = null });

        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["Polly", "react"]);
    }

    [Test]
    public async Task DiscoverAsync_SelectsFirstClaimingResolver_LeavingLocalAsFallback()
    {
        var remoteProvider = new CountingProvider(["remote.csproj"]);
        var fallbackProvider = new CountingProvider(["local.csproj"]);
        var remote = new FakeResolver(canResolve: true, remoteProvider);
        var fallbackResolver = new FakeResolver(canResolve: true, fallbackProvider);
        var nuget = new FakeEcosystemDiscoverer("nuget", []);
        var engine = new DiscoveryEngine([remote, fallbackResolver], [nuget], NullLogger<DiscoveryEngine>.Instance);

        await engine.DiscoverAsync(new DiscoveryRequest { Source = "owner/repo" });

        await Assert.That(remote.CreateCallCount).IsEqualTo(1);
        await Assert.That(fallbackResolver.CreateCallCount).IsEqualTo(0);
        await Assert.That(remoteProvider.EnumerateCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DiscoverAsync_SkipsNonClaimingResolver()
    {
        var localProvider = new CountingProvider(["local.csproj"]);
        var declining = new FakeResolver(canResolve: false, new CountingProvider([]));
        var local = new FakeResolver(canResolve: true, localProvider);
        var engine = new DiscoveryEngine(
            [declining, local],
            [new FakeEcosystemDiscoverer("nuget", [])],
            NullLogger<DiscoveryEngine>.Instance);

        await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(declining.CreateCallCount).IsEqualTo(0);
        await Assert.That(local.CreateCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DiscoverAsync_NoEcosystemDiscoverersRegistered_LogsWarning()
    {
        var logger = new CapturingLogger<DiscoveryEngine>();
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: true, new CountingProvider(["a.csproj"]))],
            [],
            logger);

        var result = await engine.DiscoverAsync(new DiscoveryRequest { Source = "." });

        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(logger.Warnings.Any(w => w.Contains("No ecosystem discoverers"))).IsTrue()
            .Because("an empty result would prune the whole inventory, so a wiring mistake must not pass silently");
    }

    [Test]
    [Arguments(null, "No file provider handles this discovery source.")]
    [Arguments("gitlab", "No file provider handles the discovery source kind 'gitlab'.")]
    public async Task DiscoverAsync_NoResolverClaims_ThrowsNamingTheSourceKind(string? sourceKind, string message)
    {
        var engine = new DiscoveryEngine(
            [new FakeResolver(canResolve: false, new CountingProvider([]))],
            [],
            NullLogger<DiscoveryEngine>.Instance);

        await Assert.That(async () => await engine.DiscoverAsync(new DiscoveryRequest { Source = ".", SourceKind = sourceKind }))
            .Throws<InvalidOperationException>()
            .WithMessage(message);
    }

    private static ConsolidatedIntegration Integration(string ecosystem, string name)
        => new(ecosystem, name, ResolvedVersion: "1.0.0", Occurrences: []);

    private static TransitivePackage Transitive(string ecosystem, string name, string version = "1.0.0")
        => new(ecosystem, name, version, ["package-lock.json"]);

    private sealed class FakeResolver(bool canResolve, IDiscoveryFileProvider provider) : IDiscoveryFileProviderResolver
    {
        public int CreateCallCount { get; private set; }

        public bool CanResolve(DiscoveryRequest request) => canResolve;

        public IDiscoveryFileProvider Create(DiscoveryRequest request)
        {
            CreateCallCount++;
            return provider;
        }
    }

    private sealed class CountingProvider(IReadOnlyList<string> files) : IDiscoveryFileProvider
    {
        public int EnumerateCallCount { get; private set; }

        public Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default)
        {
            EnumerateCallCount++;
            return Task.FromResult(files);
        }

        public Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default)
            => Task.FromResult(string.Empty);

        public string GetRelativePath(string fileKey) => fileKey;
    }
}
