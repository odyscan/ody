using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class PackagesLockDiscovererTests
{
    private static PackagesLockDiscoverer CreateDiscoverer() =>
        new(NullLogger<PackagesLockDiscoverer>.Instance);

    [Test]
    public async Task Role_IsResolutionSnapshot()
    {
        await Assert.That(CreateDiscoverer().Role).IsEqualTo(ManifestRole.ResolutionSnapshot);
    }

    [Test]
    [Arguments("packages.lock.json", true)]
    [Arguments("src/packages.lock.json", true)]
    [Arguments("packages.config", false)]
    [Arguments("App.csproj", false)]
    public async Task CanHandle_MatchesLockFileNameOnly(string path, bool expected)
    {
        await Assert.That(CreateDiscoverer().CanHandle(path)).IsEqualTo(expected);
    }

    [Test]
    public async Task DiscoverAsync_EmitsResolvedVersionsForDirectAndTransitive()
    {
        var json = """
            {
              "version": 1,
              "dependencies": {
                "net10.0": {
                  "FluentValidation": { "type": "Direct", "requested": "[11.0.0, )", "resolved": "11.0.0" },
                  "Newtonsoft.Json": { "type": "Transitive", "resolved": "13.0.3" }
                }
              }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(2);

        var fv = result.Integrations.Single(i => i.Identifier == "FluentValidation");
        await Assert.That(fv.Version).IsEqualTo("11.0.0");
        await Assert.That(fv.Ecosystem).IsEqualTo("nuget");

        var nj = result.Integrations.Single(i => i.Identifier == "Newtonsoft.Json");
        await Assert.That(nj.Version).IsEqualTo("13.0.3");
    }

    [Test]
    public async Task DiscoverAsync_DeduplicatesPackageAcrossTargetFrameworks()
    {
        var json = """
            {
              "version": 1,
              "dependencies": {
                "net9.0":  { "Serilog": { "type": "Direct", "resolved": "4.0.0" } },
                "net10.0": { "Serilog": { "type": "Direct", "resolved": "4.0.0" } }
              }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsEqualTo("4.0.0");
    }

    [Test]
    public async Task DiscoverAsync_KeepsEachVersionAPackageResolvesToAcrossTargetFrameworks()
    {
        var json = """
            {
              "version": 1,
              "dependencies": {
                "net8.0":  { "System.Text.Json": { "type": "Transitive", "resolved": "8.0.0" } },
                "net10.0": { "System.Text.Json": { "type": "Transitive", "resolved": "10.0.0" } }
              }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations.Select(i => i.Version)).IsEquivalentTo(new string?[] { "8.0.0", "10.0.0" }, CollectionOrdering.Matching).Because("each resolved version is kept, the first one first, so consolidation still takes it");
    }

    [Test]
    [Arguments("""{ "version": 1 }""")]
    [Arguments("""{ "version": 1, "dependencies": [] }""")]
    public async Task DiscoverAsync_NoDependenciesObject_ReturnsEmptyWithoutAParseFailure(string json)
    {
        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_FrameworkEntryIsNotAnObject_SkipsJustThatEntry()
    {
        var json = """
            {
              "version": 1,
              "dependencies": {
                "net8.0": [],
                "net9.0": { "A": { "resolved": "1.0.0" } }
              }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["A"]);
    }

    [Test]
    public async Task DiscoverAsync_EmptyContent_ReturnsEmpty()
    {
        var result = await CreateDiscoverer().DiscoverAsync("   ", "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_DeeplyNestedJson_RefusesTheWholeDocument()
    {
        var json = $$"""
            {
              "version": 1,
              "dependencies": {
                "net10.0": {
                  "FluentValidation": { "type": "Direct", "resolved": "11.0.0" }
                }
              },
              "hostile": {{HostileManifest.OverDeepBranch}}
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(json, "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty().Because("raising ManifestBounds.MaxDepth would bring back the readable FluentValidation");
    }

    [Test]
    public async Task DiscoverAsync_MalformedJson_ReturnsEmptyAndSaysTheParseFailed()
    {
        var result = await CreateDiscoverer().DiscoverAsync("{ not valid", "packages.lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }
}
