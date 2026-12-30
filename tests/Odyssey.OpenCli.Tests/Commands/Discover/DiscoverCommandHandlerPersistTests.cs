using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerPersistTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();
    private readonly string _repoRoot;
    private readonly OdysseyWorkspace _workspace;
    private readonly SqliteLocalStore _store;

    public DiscoverCommandHandlerPersistTests()
    {
        _repoRoot = _fixture.RepoRoot;
        _workspace = _fixture.Workspace;
        _store = _fixture.Store;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_PersistsEngineIntegrationsWithOccurrences()
    {
        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("nuget", "FluentValidation", "12.1.1",
            [
                new IntegrationOccurrence("src/App.csproj", null, "12.1.1", IsFrozen: true),
            ]),
            new ConsolidatedIntegration("npm", "react", null,
            [
                new IntegrationOccurrence("web/package.json", "^19.0.0", null, IsFrozen: false),
            ]),
        ]);

        var exitCode = await RunAsync(engine);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations).Count().IsEqualTo(2);

        var validation = integrations.Single(i => i.Identifier == "FluentValidation");
        await Assert.That(validation.Ecosystem).IsEqualTo("nuget");
        await Assert.That(validation.ResolvedVersion).IsEqualTo("12.1.1");

        var occurrences = await _store.ListOccurrencesAsync(validation.Id, CancellationToken.None);
        await Assert.That(occurrences).Count().IsEqualTo(1);
        await Assert.That(occurrences[0].ManifestPath).IsEqualTo("src/App.csproj");

        var react = integrations.Single(i => i.Identifier == "react");
        await Assert.That(react.ResolvedVersion).IsNull();
    }

    [Test]
    public async Task RunAsync_NuGetPackageUnderPackageSourceMapping_PersistsPrivateFeedUrl()
    {
        await File.WriteAllTextAsync(Path.Combine(_repoRoot, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="https://nuget.acme.internal/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="acme">
                  <package pattern="Acme.*" />
                </packageSource>
              </packageSourceMapping>
            </configuration>
            """);

        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("nuget", "Acme.Widgets", "1.2.3",
                [new IntegrationOccurrence("src/App.csproj", null, "1.2.3", IsFrozen: true)]),
        ]);

        await RunAsync(engine);

        var entry = (await ReadIntegrationsAsync()).Single();
        await Assert.That(entry.ResolvedFeedUrl).IsEqualTo("https://nuget.acme.internal/v3/index.json");
    }

    [Test]
    public async Task RunAsync_NuGetPackageWithNoConfig_PersistsDefaultFeedUrl()
    {
        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("nuget", "Newtonsoft.Json", "13.0.3",
                [new IntegrationOccurrence("src/App.csproj", null, "13.0.3", IsFrozen: true)]),
        ]);

        await RunAsync(engine);

        var entry = (await ReadIntegrationsAsync()).Single();
        await Assert.That(entry.ResolvedFeedUrl).IsEqualTo("https://api.nuget.org/v3/index.json");
    }

    [Test]
    public async Task RunAsync_NpmScopedPackageUnderScopedRegistry_PersistsPrivateRegistryUrl()
    {
        await File.WriteAllTextAsync(Path.Combine(_repoRoot, ".npmrc"),
            "@acme:registry=https://npm.acme.internal/\n");

        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("npm", "@acme/widgets", "1.2.3",
                [new IntegrationOccurrence("web/package.json", "^1.2.3", "1.2.3", IsFrozen: false)]),
        ]);

        await RunAsync(engine);

        var entry = (await ReadIntegrationsAsync()).Single();
        await Assert.That(entry.ResolvedFeedUrl).IsEqualTo("https://npm.acme.internal/");
    }

    [Test]
    public async Task RunAsync_NpmUnscopedPackageWithNoConfig_PersistsDefaultRegistryUrl()
    {
        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("npm", "react", "18.3.1",
                [new IntegrationOccurrence("web/package.json", "^18.0.0", "18.3.1", IsFrozen: false)]),
        ]);

        await RunAsync(engine);

        var entry = (await ReadIntegrationsAsync()).Single();
        await Assert.That(entry.ResolvedFeedUrl).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
    }

    [Test]
    public async Task RunAsync_PersistsTransitivePackagesWithTheFeedTheirLockFilesRouteTo()
    {
        Directory.CreateDirectory(Path.Combine(_repoRoot, "web"));
        await File.WriteAllTextAsync(Path.Combine(_repoRoot, "web", ".npmrc"),
            "@acme:registry=https://npm.acme.internal/\n");
        var engine = new FakeDiscoveryEngine(new RepositoryDiscovery(
            [],
            [
                new TransitivePackage("npm", "@acme/internal", "2.0.0", ["web/package-lock.json"]),
                new TransitivePackage("npm", "minimist", "1.2.5", ["web/package-lock.json"]),
            ],
            ["npm"]));

        await RunAsync(engine);

        var packages = await _fixture.TransitivePackages.ListAsync(CancellationToken.None);
        await Assert.That(packages.Select(p => (p.Identifier, p.SourceFeedUrl))).IsEquivalentTo(
        [
            ("@acme/internal", "https://npm.acme.internal/"),
            ("minimist", NpmEcosystem.DefaultRegistryUrl),
        ]).Because("the .npmrc sits beside the lock file only, so the feed is resolved from the lock's directory");
        await Assert.That(packages[1].Files).IsEquivalentTo(["web/package-lock.json"]);
        await Assert.That(await _fixture.TransitivePackages.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task RunAsync_UnreadableNuGetConfig_KeepsTransitivePackagesOffThePublicFeed()
    {
        await File.WriteAllTextAsync(Path.Combine(_repoRoot, "nuget.config"), "<configuration><packageSources>");
        var engine = new FakeDiscoveryEngine(new RepositoryDiscovery(
            [
                new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
                    [new IntegrationOccurrence("App.csproj", "3.1.1", "3.1.1", IsFrozen: false)]),
            ],
            [new TransitivePackage("nuget", "Acme.Internal", "2.0.0", ["packages.lock.json"])],
            ["nuget"]));

        await RunAsync(engine);

        var package = (await _fixture.TransitivePackages.ListAsync(CancellationToken.None)).Single();
        await Assert.That(BuiltInEcosystems.Facts.IsPublicFeed("nuget", package.SourceFeedUrl)).IsFalse()
            .Because("the config that failed to parse may have routed the package to a private feed, "
                + "so the pair must not be sent to OSV");
        await Assert.That((await ReadIntegrationsAsync()).Single().ResolvedFeedUrl)
            .IsEqualTo(NuGetEcosystem.DefaultRegistryUrl)
            .Because("the integration keeps the default feed it always had");
    }

    [Test]
    public async Task RunAsync_Scoped_ReplacesOnlyTheTransitivePackagesInScope()
    {
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("nuget", "System.Text.Json", "8.0.0", ["packages.lock.json"], string.Empty)],
            ["nuget"],
            UnreadSources.None,
            CancellationToken.None);
        var engine = new FakeDiscoveryEngine(new RepositoryDiscovery(
            [], [new TransitivePackage("npm", "minimist", "1.2.5", ["package-lock.json"])], ["npm"]));

        await RunAsync(engine, filter: new DiscoveryFilter(["npm"], null));

        var packages = await _fixture.TransitivePackages.ListAsync(CancellationToken.None);
        await Assert.That(packages.Select(p => p.Identifier)).IsEquivalentTo(["minimist", "System.Text.Json"]);
    }

    [Test]
    public async Task RunAsync_LockFileFailed_KeepsThatEcosystemsTransitivePackages()
    {
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("npm", "minimist", "1.2.5", ["package-lock.json"], string.Empty)],
            ["npm"],
            UnreadSources.None,
            CancellationToken.None);
        var engine = new FakeDiscoveryEngine(new RepositoryDiscovery([], [], ["npm"]) { FailedLockEcosystems = ["npm"] });

        await RunAsync(engine);

        var packages = await _fixture.TransitivePackages.ListAsync(CancellationToken.None);
        await Assert.That(packages.Select(p => p.Identifier)).IsEquivalentTo(["minimist"]);
    }

    [Test]
    public async Task RunAsync_ManifestFailed_KeepsTheOtherVersionsItDeclared()
    {
        await _fixture.TransitivePackages.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("nuget", "Newtonsoft.Json", "12.0.3", ["b/b.csproj"], string.Empty)],
            [],
            UnreadSources.None,
            CancellationToken.None);
        var engine = new FakeDiscoveryEngine(new RepositoryDiscovery([], [], []) { FailedManifests = ["b/b.csproj"] });

        await RunAsync(engine);

        var packages = await _fixture.TransitivePackages.ListAsync(CancellationToken.None);
        await Assert.That(packages.Select(p => p.Version)).IsEquivalentTo(["12.0.3"]);
    }

    [Test]
    public async Task RunAsync_RestApiIntegration_PersistsEmptyFeedUrl()
    {
        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("rest-api", "api.stripe.com", null,
                [new IntegrationOccurrence("appsettings.json", null, null, IsFrozen: false)]),
        ]);

        await RunAsync(engine);

        var entry = (await ReadIntegrationsAsync()).Single();
        await Assert.That(entry.ResolvedFeedUrl).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RunAsync_PersistsIsFrozenAndMetadataBags_RoundTrip()
    {
        var occurrenceBag = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0") } };
        var integrationBag = new JsonObject { ["npm"] = new JsonObject { ["lockFileType"] = "pnpm" } };
        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("nuget", "Polly", "8.4.0",
            [
                new IntegrationOccurrence("src/App.csproj", "[8.4.0]", "8.4.0", IsFrozen: true, Metadata: occurrenceBag),
            ]),
            new ConsolidatedIntegration("npm", "react", "18.3.1",
            [
                new IntegrationOccurrence("web/package.json", "^18.2.0", "18.3.1", IsFrozen: false),
            ],
            Metadata: integrationBag),
        ]);

        var exitCode = await RunAsync(engine);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadIntegrationsAsync();

        var polly = integrations.Single(i => i.Identifier == "Polly");
        var pollyOccurrences = await _store.ListOccurrencesAsync(polly.Id, CancellationToken.None);
        await Assert.That(pollyOccurrences[0].IsFrozen).IsTrue();
        await Assert.That(JsonNode.DeepEquals(pollyOccurrences[0].Metadata, occurrenceBag)).IsTrue();

        var react = integrations.Single(i => i.Identifier == "react");
        await Assert.That(JsonNode.DeepEquals(react.Metadata, integrationBag)).IsTrue();
        var reactOccurrences = await _store.ListOccurrencesAsync(react.Id, CancellationToken.None);
        await Assert.That(reactOccurrences[0].IsFrozen).IsFalse();
    }

    [Test]
    public async Task RunAsync_RequestsDiscoveryForTheWorkspaceRoot()
    {
        var engine = new FakeDiscoveryEngine([]);

        await RunAsync(engine);

        await Assert.That(engine.LastRequest).IsNotNull();
        await Assert.That(engine.LastRequest!.Source).IsEqualTo(_workspace.RepositoryRoot);
    }

    [Test]
    public async Task RunAsync_JsonUntrackAbsent_ReportsAbsentAsUntracked()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var output = new StringWriter();

        var exitCode = await RunAsync(engine, untrackAbsent: true, format: OutputFormat.Json, output: output);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var stale = JsonDocument.Parse(output.ToString()).RootElement
            .GetProperty("ecosystems").EnumerateArray()
            .SelectMany(e => e.GetProperty("integrations").EnumerateArray())
            .Single(i => i.GetProperty("identifier").GetString() == "Stale.Package");
        await Assert.That(stale.GetProperty("state").GetString()).IsEqualTo("removed");
        await Assert.That(stale.GetProperty("isTracked").GetBoolean()).IsFalse();
    }

    [Test]
    public async Task RunAsync_SetsFilterOnTheDiscoveryRequest()
    {
        var engine = new FakeDiscoveryEngine([]);
        var filter = new DiscoveryFilter(["nuget"], "Microsoft.*");

        await RunAsync(engine, filter: filter);

        await Assert.That(engine.LastRequest!.Filter).IsEqualTo(filter);
    }

    [Test]
    public async Task RunAsync_WithRealEngine_DiscoversManifestsDescendsPackagesAndSkipsBuildOutput()
    {
        WriteRepoFile("src/App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><PackageReference Include="FluentValidation" Version="12.1.0" /></ItemGroup>
            </Project>
            """);
        WriteRepoFile("web/package.json", """{ "dependencies": { "react": "18.2.0" } }""");
        WriteRepoFile("packages/ui/package.json", """{ "dependencies": { "zod": "3.23.0" } }""");
        WriteRepoFile("packages/api/Api.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><PackageReference Include="Dapper" Version="2.1.0" /></ItemGroup>
            </Project>
            """);
        WriteRepoFile("bin/Skipped.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><PackageReference Include="ShouldNotAppear" Version="1.0.0" /></ItemGroup>
            </Project>
            """);
        WriteRepoFile("node_modules/foo/package.json", """{ "dependencies": { "shouldnotappear": "1.0.0" } }""");

        using var provider = BuildRealEngineProvider();
        var engine = provider.GetRequiredService<IDiscoveryEngine>();

        var exitCode = await RunAsync(engine);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();

        await Assert.That(names).Contains("FluentValidation");
        await Assert.That(names).Contains("react");
        await Assert.That(names).Contains("zod");
        await Assert.That(names).Contains("Dapper");
        await Assert.That(names).DoesNotContain("ShouldNotAppear");
        await Assert.That(names).DoesNotContain("shouldnotappear");
    }

    private static ServiceProvider BuildRealEngineProvider()
        => new ServiceCollection()
            .AddLogging()
            .AddIntegrationDiscovery()
            .BuildServiceProvider();

    private void WriteRepoFile(string relativePath, string content)
    {
        var full = Path.Combine(_repoRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private Task<int> RunAsync(
        IDiscoveryEngine engine,
        DiscoveryFilter? filter = null,
        bool untrackAbsent = false,
        OutputFormat format = OutputFormat.Text,
        TextWriter? output = null) =>
        _fixture.RunAsync(engine, new()
        {
            Filter = filter,
            UntrackAbsent = untrackAbsent,
            Format = format,
            Output = output,
        });

    private Task SeedIntegrationAsync(string ecosystem, string name, string version) =>
        _fixture.SeedIntegrationAsync(ecosystem, name, version);

    private Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync() => _fixture.ReadIntegrationsAsync();
}
