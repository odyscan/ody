using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet;
using Odyssey.NuGet.Discovery;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class FeedResolverTests
{
    private const string Root = "repo";
    private const string AcmeNpm = "https://npm.acme.test/";

    private static FeedResolver Resolver(FakeFileSystem files) =>
        new(Root, new NuGetConfigReader(files, NullLogger<NuGetConfigReader>.Instance), new NpmConfigReader(files, NullLogger<NpmConfigReader>.Instance, userConfigDirectory: string.Empty));

    private static string NuGetConfig(string url) => $"""
        <configuration>
          <packageSources>
            <clear />
            <add key="acme" value="{url}" />
          </packageSources>
        </configuration>
        """;

    [Test]
    public async Task Resolve_ANestedNpmrcRoutesTheScope_ReturnsItsRegistry()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/web/.npmrc"] = $"@acme:registry={AcmeNpm}",
        });

        var feed = Resolver(files).Resolve("npm", "@acme/ui", ["web/package.json"]);

        await Assert.That(feed).IsEqualTo(AcmeNpm);
    }

    [Test]
    public async Task ResolveUncovered_APackageAnotherProjectGetsFromAPrivateFeed_IsPrivateAtEveryVersion()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/services/nuget.config"] = NuGetConfig("https://nuget.acme.test/v3/index.json"),
        });
        var discovery = new RepositoryDiscovery(
            [
                new ConsolidatedIntegration("nuget", "Acme.Internal", "2.0.0",
                    [new IntegrationOccurrence("services/x.csproj", null, "2.0.0", IsFrozen: false)]),
            ],
            [
                new TransitivePackage("nuget", "acme.internal", "1.0.0", ["tools/t.csproj"]),
                new TransitivePackage("nuget", "Serilog", "2.12.0", ["tools/t.csproj"]),
            ],
            []);

        var feeds = Resolver(files).ResolveUncovered(discovery);

        await Assert.That(feeds.Select(f => f.FeedUrl))
            .IsEquivalentTo(["https://nuget.acme.test/v3/index.json", NuGetEcosystem.DefaultRegistryUrl], CollectionOrdering.Matching)
            .Because("a private package name must never reach a public advisory service");
    }

    [Test]
    public async Task ResolveUncovered_APackageOnlyALockFileShowsAsPrivate_IsPrivate()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/services/nuget.config"] = NuGetConfig("https://nuget.acme.test/v3/index.json"),
        });
        var discovery = new RepositoryDiscovery(
            [
                new ConsolidatedIntegration("nuget", "Acme.Internal", "2.0.0",
                    [new IntegrationOccurrence("a/a.csproj", null, "2.0.0", IsFrozen: false)])
                {
                    LockFiles = ["services/packages.lock.json"],
                },
            ],
            [new TransitivePackage("nuget", "Acme.Internal", "1.0.0", ["tools/t.csproj"])],
            ["nuget"]);

        var feeds = Resolver(files).ResolveUncovered(discovery);

        await Assert.That(feeds.Single().FeedUrl).IsEqualTo("https://nuget.acme.test/v3/index.json");
    }

    [Test]
    public async Task Resolve_NoConfig_ReturnsTheEcosystemDefault()
    {
        var resolver = Resolver(new FakeFileSystem(new Dictionary<string, string>()));

        await Assert.That(resolver.Resolve("npm", "react", ["package.json"])).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
        await Assert.That(resolver.Resolve("nuget", "Serilog", ["App.csproj"])).IsEqualTo(NuGetEcosystem.DefaultRegistryUrl);
    }

    [Test]
    public async Task Resolve_ANuGetConfigNamesAPrivateFeed_ReturnsIt()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/nuget.config"] = NuGetConfig("https://nuget.acme.test/v3/index.json"),
        });

        var feed = Resolver(files).Resolve("NuGet", "Acme.Core", ["src/App.csproj"]);

        await Assert.That(feed).IsEqualTo("https://nuget.acme.test/v3/index.json");
    }

    [Test]
    public async Task Resolve_OneOccurrenceOnAPublicMirror_PrefersAnotherOccurrencesPrivateFeed()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/a/.npmrc"] = "registry=https://registry.yarnpkg.com/",
            ["repo/b/.npmrc"] = $"registry={AcmeNpm}",
        });

        var feed = Resolver(files).Resolve("npm", "left-pad", ["a/package.json", "b/package.json"]);

        await Assert.That(feed).IsEqualTo(AcmeNpm)
            .Because("yarnpkg.com is npm's own registry under another name, so it is public and must not win over a private feed");
    }

    [Test]
    public async Task Resolve_AnUnreadableNuGetConfig_FailsClosedOnlyWhenAsked()
    {
        var files = new FakeFileSystem(
            new Dictionary<string, string> { ["repo/nuget.config"] = NuGetConfig("https://nuget.acme.test/v3/index.json") },
            unreadable: new HashSet<string> { "repo/nuget.config" });

        await Assert.That(Resolver(files).Resolve("nuget", "Acme.Core", ["App.csproj"]))
            .IsEqualTo(NuGetEcosystem.DefaultRegistryUrl);
        await Assert.That(Resolver(files).FailClosed().Resolve("nuget", "Acme.Core", ["App.csproj"]))
            .IsEqualTo(FeedResolver.UnreadableConfigFeed);
    }

    [Test]
    public async Task Resolve_AnUnreadableNpmrc_FailsClosedOnlyWhenAsked()
    {
        var files = new FakeFileSystem(
            new Dictionary<string, string> { ["repo/.npmrc"] = $"registry={AcmeNpm}" },
            unreadable: new HashSet<string> { "repo/.npmrc" });

        await Assert.That(Resolver(files).Resolve("npm", "left-pad", ["package.json"]))
            .IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
        await Assert.That(Resolver(files).FailClosed().Resolve("npm", "left-pad", ["package.json"]))
            .IsEqualTo(FeedResolver.UnreadableConfigFeed);
    }

    [Test]
    public async Task Resolve_AnEcosystemWithoutAFeed_ReturnsEmpty()
    {
        var resolver = Resolver(new FakeFileSystem(new Dictionary<string, string>())).FailClosed();

        await Assert.That(resolver.Resolve("rest-api", "api.stripe.com", ["src/client.ts"])).IsEmpty();
    }

    [Test]
    public async Task Resolve_TwoPackagesInOneDirectory_ReadTheConfigOnce()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/.npmrc"] = $"registry={AcmeNpm}",
        });
        var resolver = Resolver(files);

        resolver.Resolve("npm", "react", ["package.json"]);
        resolver.Resolve("npm", "vue", ["package.json"]);

        await Assert.That(files.Reads).IsEqualTo(1);
    }

    [Test]
    public async Task FailClosed_AfterTheResolverReadAConfig_DoesNotReadItAgain()
    {
        var files = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/.npmrc"] = $"registry={AcmeNpm}",
        });
        var resolver = Resolver(files);

        resolver.Resolve("npm", "react", ["package.json"]);
        resolver.FailClosed().Resolve("npm", "minimist", ["package-lock.json"]);

        await Assert.That(files.Reads).IsEqualTo(1);
    }
}
