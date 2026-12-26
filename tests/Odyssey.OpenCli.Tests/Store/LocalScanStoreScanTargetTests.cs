using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class LocalScanStoreScanTargetTests : IDisposable
{
    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task LoadScanTargetAsync_UnknownIntegrationId_ReturnsNull()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(Guid.NewGuid(), CancellationToken.None);

        await Assert.That(target).IsNull();
    }

    [Test]
    [Arguments("12.1.1", false)]
    [Arguments("12.2.0-rc.1", true)]
    public async Task LoadScanTargetAsync_TracksPrereleasesOnlyWhenTheWorkspaceRunsOne(string version, bool expected)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "FluentValidation", version: version));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.TracksPrerelease).IsEqualTo(expected);
    }

    [Test]
    public async Task LoadScanTargetAsync_NuGetIntegration_PollsPersistedFeed()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "FluentValidation", version: "12.1.1", feedUrl: "https://nuget.acme.internal/v3/index.json"));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target).IsNotNull();
        await Assert.That(target!.Id).IsEqualTo(entry.Id);
        await Assert.That(target.Name).IsEqualTo("FluentValidation");
        await Assert.That(target.Ecosystem).IsEqualTo("nuget");
        await Assert.That(target.PackageId).IsEqualTo("FluentValidation");
        await Assert.That(target.LatestKnownVersion).IsEqualTo("12.1.1");
        await Assert.That(target.Sources).Count().IsEqualTo(1);
        await Assert.That(target.Sources[0].Type).IsEqualTo(ScanSourceType.NuGet)
            .Because("the type is the canonical constant, not the ecosystem string that happens to be spelled the same");
        await Assert.That(target.Sources[0].Ecosystem).IsEqualTo("nuget");
        await Assert.That(target.Sources[0].Url).IsEqualTo("https://nuget.acme.internal/v3/index.json");
        await Assert.That(target.Sources[0].Credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task LoadScanTargetAsync_NuGetPrivateFeed_AppliesEnvInterpolatedCredentialToSource()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        const string feedUrl = "https://nuget.acme.internal/v3/index.json";
        await File.WriteAllTextAsync(Path.Combine(_fixture.RepoRoot, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="{feedUrl}" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="Username" value="ci" />
                  <add key="ClearTextPassword" value="%ACME_PAT%" />
                </acme>
              </packageSourceCredentials>
            </configuration>
            """);

        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(Allowlist);
        var resolver = new FeedCredentialResolver(
            _fixture.Workspace,
            [
                new NuGetCredentialReader(
                    fileSystem, trustPolicy, NullLogger<NuGetCredentialReader>.Instance,
                    environmentLookup: name => name == "ACME_PAT" ? "token-from-env" : null),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);
        var scanStore = new LocalScanStore(_fixture.LocalStore, _fixture.Versions, resolver, new AmbientGitHubTokenReader(NullLogger.Instance, ghCliLookup: StubGhCli.None));

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Acme.Sdk", version: "1.0.0", feedUrl: feedUrl));

        var target = await scanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources[0].Credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(target.Sources[0].Credential.Token).IsEqualTo("token-from-env");
    }

    [Test]
    public async Task LoadScanTargetAsync_ResolvesCredentialFromNestedManifestConfig()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        const string feedUrl = "https://nuget.acme.internal/v3/index.json";
        var nestedDir = Path.Combine(_fixture.RepoRoot, "src", "App");
        Directory.CreateDirectory(nestedDir);
        await File.WriteAllTextAsync(Path.Combine(nestedDir, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="{feedUrl}" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="ClearTextPassword" value="nested-secret" />
                </acme>
              </packageSourceCredentials>
            </configuration>
            """);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Acme.Sdk", version: "1.0.0", feedUrl: feedUrl));
        await _fixture.LocalStore.ReplaceOccurrencesAsync(
            entry.Id,
            [new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/App/App.csproj", IsFrozen = true }],
            CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources[0].Credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(target.Sources[0].Credential.Token).IsEqualTo("nested-secret");
    }

    [Test]
    public async Task LoadScanTargetAsync_NpmIntegration_PollsPersistedFeed()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "npm", name: "react", version: "^19.0.0", feedUrl: "https://npm.acme.internal"));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target).IsNotNull();
        await Assert.That(target!.Ecosystem).IsEqualTo("npm");
        await Assert.That(target.PackageId).IsEqualTo("react");
        await Assert.That(target.Sources).Count().IsEqualTo(1);
        await Assert.That(target.Sources[0].Type).IsEqualTo(ScanSourceType.Npm);
        await Assert.That(target.Sources[0].Url).IsEqualTo("https://npm.acme.internal");
    }

    [Test]
    public async Task LoadScanTargetAsync_ScannableEcosystemWithEmptyFeed_ReturnsNull()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Serilog", version: "3.1.1", feedUrl: ""));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target).IsNull();
    }

    [Test]
    public async Task LoadScanTargetAsync_ResolvedVersion_IsUsedVerbatimAsLatestKnownVersion()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "npm", name: "react", version: "19.0.0"));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.LatestKnownVersion).IsEqualTo("19.0.0");
    }

    [Test]
    public async Task LoadScanTargetAsync_UnresolvedVersion_ReturnsNullLatestKnownVersion()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "npm", name: "react", version: null));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.LatestKnownVersion).IsNull()
            .Because("a null latest known version means \"report every version the registry has\"");
    }

    [Test]
    public async Task LoadScanTargetAsync_ReloadingSameIntegration_IsAllowed()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Polly", version: "8.0.0"));

        var first = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);
        var second = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(first!.Id).IsEqualTo(second!.Id);
    }

    [Test]
    public async Task LoadScanTargetAsync_EntryWithEmptyVersion_LatestKnownVersionIsNull()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Polly", version: string.Empty));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.LatestKnownVersion).IsNull();
    }

    [Test]
    public async Task LoadScanTargetAsync_UnknownEcosystem_ReturnsNull()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);

        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "cargo", name: "serde", version: "1.0.0"));

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target).IsNull();
    }

    [Test]
    public async Task LoadScanTargetAsync_MergesPersistedEnrichmentSources_AsTypedSourcesAfterTheRegistrySource()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Polly", version: "8.4.0"));

        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases,
                    "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false),
                new DiscoveredEnrichmentSource(ScanSourceType.Changelog,
                    "https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md", "CHANGELOG.md", "", true),
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources).Count().IsEqualTo(3);
        await Assert.That(target.Sources[0].Type).IsEqualTo(ScanSourceType.NuGet);
        await Assert.That(target.Sources[0].Ecosystem).IsEqualTo("nuget");
        await Assert.That(target.Sources.Skip(1).Select(s => s.Ecosystem).Distinct())
            .IsEquivalentTo(new[] { string.Empty })
            .Because("only the registry source names an ecosystem, so a changelog never reaches a detector");
        var releases = target.Sources.Single(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/App-vNext/Polly/releases");
        var changelog = target.Sources.Single(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog.Url).IsEqualTo("https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md");
        await Assert.That(releases.Id).IsNotEqualTo(changelog.Id);
        await Assert.That(releases.Id).IsNotEqualTo(target.Sources[0].Id);
    }

    [Test]
    public async Task LoadScanTargetAsync_AmbientGitHubToken_FillsGitHubEnrichmentSourcesOnly()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Polly", version: "8.4.0"));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases,
                    "https://api.github.com/repos/App-vNext/Polly/releases", "GitHub Releases", "", false),
                new DiscoveredEnrichmentSource(ScanSourceType.Changelog,
                    "https://example.com/CHANGELOG.md", "CHANGELOG.md", "", true),
            ],
            DateTime.UtcNow,
            CancellationToken.None);
        var scanStore = new LocalScanStore(_fixture.LocalStore, _fixture.Versions, CreateCredentialResolver(_fixture.Workspace),
            new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: StubEnvironment.With(("GITHUB_TOKEN", "ghp_abc")),
                ghCliLookup: StubGhCli.None));

        var target = await scanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources[0].Credential).IsEqualTo(AuthCredential.None)
            .Because("the registry source keeps what the ecosystem config resolved, which here is anonymous");
        var releases = target.Sources.Single(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Credential.Token).IsEqualTo("ghp_abc");
        await Assert.That(releases.Credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
        var changelog = target.Sources.Single(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog.Credential).IsEqualTo(AuthCredential.None)
            .Because("a changelog somewhere other than GitHub never sees the GitHub token");
    }

    [Test]
    public async Task LoadScanTargetAsync_EnrichmentSourceWithAVersionRange_CarriesIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Grpc.Core.Api", version: "2.46.6"));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases,
                    "https://api.github.com/repos/grpc/grpc-dotnet/releases", "GitHub Releases", "", false)
                {
                    FirstVersion = "2.47.0-pre1",
                    EndVersion = "3.0.0",
                },
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var releases = target!.Sources.Single(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.FirstVersion).IsEqualTo("2.47.0-pre1");
        await Assert.That(releases.EndVersion).IsEqualTo("3.0.0");
    }

    [Test]
    [Arguments("https://github.com/dotnet/aspire/blob/HEAD/src/Aspire.Hosting/CHANGELOG.md",
        "a monorepo package's own changelog is stored as its blob URL, which the changelog enricher reads as that file")]
    [Arguments("https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md")]
    [Arguments("https://github.com/App-vNext/Polly")]
    [Arguments("https://example.com/CHANGELOG.md")]
    public async Task LoadScanTargetAsync_ChangelogSource_KeepsItsStoredUrl(string url, string because = "")
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Aspire.Hosting", version: "9.0.0"));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new DiscoveredEnrichmentSource(ScanSourceType.Changelog, url, "CHANGELOG.md", "", true)],
            DateTime.UtcNow,
            CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources.Single(s => s.Type == ScanSourceType.Changelog).Url).IsEqualTo(url)
            .Because(because);
    }

    [Test]
    public async Task LoadScanTargetAsync_SkipsEnrichmentSourcesWhoseTypeIsNotAnEnricherType()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry(ecosystem: "nuget", name: "Polly", version: "8.4.0"));

        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                new DiscoveredEnrichmentSource(ScanSourceType.Blog, "https://example.com/feed", "Junk", "", false),
                new DiscoveredEnrichmentSource(ScanSourceType.Changelog,
                    "https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md", "CHANGELOG.md", "", true),
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        var target = await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await Assert.That(target!.Sources).Count().IsEqualTo(2)
            .Because("the registry plus the one recognised changelog; the unmappable type is dropped");
        await Assert.That(target.Sources.Any(s => s.Url == "https://example.com/feed")).IsFalse();
        await Assert.That(target.Sources.Any(s => s.Type == ScanSourceType.Changelog)).IsTrue();
    }
}
