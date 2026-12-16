using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using Odyssey.Npm;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class FeedCredentialResolverTests : IDisposable
{
    private const string FeedUrl = "https://nuget.acme.internal/v3/index.json";

    private readonly string _repoRoot;
    private readonly OdysseyWorkspace _workspace;

    public FeedCredentialResolverTests()
    {
        _repoRoot = Path.Combine(Path.GetTempPath(), "odyssey-credresolver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_repoRoot);
        _workspace = new OdysseyWorkspace(_repoRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_repoRoot))
        {
            Directory.Delete(_repoRoot, recursive: true);
        }
    }

    /// <summary>
    /// The configs live in the scanned repository, which is untrusted, so the feed host is allowlisted to keep
    /// the trust rule out of tests about dispatch and search order.
    /// </summary>
    private static readonly CredentialHostAllowlist Allowlist =
        CredentialHostAllowlist.Parse(["nuget.acme.internal", "npm.acme.internal"]);

    private FeedCredentialResolver CreateResolver() => CreateResolver(Allowlist);

    private FeedCredentialResolver CreateResolver(CredentialHostAllowlist allowlist)
    {
        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(allowlist);
        return new FeedCredentialResolver(
            _workspace,
            [
                new NuGetCredentialReader(fileSystem, trustPolicy, NullLogger<NuGetCredentialReader>.Instance),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);
    }

    private void WriteNuGetConfig(string relativeDirectory, string password)
    {
        var directory = Path.Combine(_repoRoot, relativeDirectory);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="{FeedUrl}" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="ClearTextPassword" value="{password}" />
                </acme>
              </packageSourceCredentials>
            </configuration>
            """);
    }

    [Test]
    public async Task Resolve_UnknownEcosystem_ReturnsNone()
    {
        var credential = CreateResolver().Resolve("cargo", FeedUrl);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task Resolve_EmptyFeed_ReturnsNone()
    {
        var credential = CreateResolver().Resolve(NuGetEcosystem.Key, string.Empty);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task Resolve_RepoRootConfig_ReturnsCredential()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "root-secret");

        var credential = CreateResolver().Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(credential.Token).IsEqualTo("root-secret");
    }

    [Test]
    public async Task Resolve_NestedManifestConfig_IsFoundFromManifestDirectory()
    {
        WriteNuGetConfig(relativeDirectory: "src/app", password: "nested-secret");

        var fromNested = CreateResolver()
            .Resolve(NuGetEcosystem.Key, FeedUrl, ["src/app"]);
        var fromRootOnly = CreateResolver()
            .Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(fromNested.Token).IsEqualTo("nested-secret");
        await Assert.That(fromRootOnly).IsEqualTo(AuthCredential.None)
            .Because("without the manifest directory the nested config is out of reach, so the feed scans anonymously");
    }

    [Test]
    public async Task Resolve_CredentialDeclaredOnlyInsideTheRepository_ReturnsNone()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "repo-secret");
        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(CredentialHostAllowlist.Empty);
        var resolver = new FeedCredentialResolver(
            _workspace,
            [
                new NuGetCredentialReader(fileSystem, trustPolicy, NullLogger<NuGetCredentialReader>.Instance),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);

        var credential = resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(credential).IsEqualTo(AuthCredential.None)
            .Because("the config is committed in the scanned repository and nothing else names the host");
    }

    [Test]
    public async Task Resolve_WhenScanningBeneathTheCheckoutRoot_StillDistrustsTheRepositorysOwnConfig()
    {
        Directory.CreateDirectory(Path.Combine(_repoRoot, ".git"));
        WriteNuGetConfig(relativeDirectory: ".", password: "repo-secret");
        var scanPath = Path.Combine(_repoRoot, "src", "app");
        Directory.CreateDirectory(scanPath);

        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(CredentialHostAllowlist.Empty);
        var resolver = new FeedCredentialResolver(
            new OdysseyWorkspace(scanPath),
            [
                new NuGetCredentialReader(fileSystem, trustPolicy, NullLogger<NuGetCredentialReader>.Instance),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);

        var credential = resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(credential).IsEqualTo(AuthCredential.None)
            .Because("'ody scan --path src/app' puts the repository's own config above the scan path, and it is "
                + "still the repository's, so it must not vouch for its host");
    }

    [Test]
    public async Task Resolve_WhenTheGateDenies_WarnsOnceRatherThanOncePerManifestDirectory()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "repo-secret");
        var manifestDirectories = Enumerable.Range(0, 5).Select(i => $"src/app{i}").ToArray();
        foreach (var directory in manifestDirectories)
        {
            Directory.CreateDirectory(Path.Combine(_repoRoot, directory));
        }

        var fileSystem = new RealFileSystem();
        var trustPolicy = new CredentialTrustPolicy(CredentialHostAllowlist.Empty);
        var logger = new CapturingLogger<NuGetCredentialReader>();
        var resolver = new FeedCredentialResolver(
            _workspace,
            [
                new NuGetCredentialReader(fileSystem, trustPolicy, logger),
                new NpmCredentialReader(fileSystem, trustPolicy, NullLogger<NpmCredentialReader>.Instance),
            ], NullLogger<FeedCredentialResolver>.Instance);

        var credential = resolver.Resolve(NuGetEcosystem.Key, FeedUrl, manifestDirectories);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
        await Assert.That(logger.Warnings).HasSingleItem()
            .Because("every other root would be refused the same way, so asking them only repeats the warning");
    }

    [Test]
    public async Task Resolve_NpmEcosystem_DispatchesToTheNpmReaderWithTheSameArgumentOrder()
    {
        var directory = Path.Combine(_repoRoot, "src", "web");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            Path.Combine(directory, ".npmrc"), "//npm.acme.internal/:_authToken=npm-secret");

        var credential = CreateResolver().Resolve(NpmEcosystem.Key, "https://npm.acme.internal/", ["src/web"]);

        await Assert.That(credential.Token).IsEqualTo("npm-secret")
            .Because("the npm reader takes two string paths that are easy to swap");
    }

    [Test]
    public async Task Resolve_WhenTheGateRefuses_RecordsTheRefusalForTheScanReport()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "repo-secret");
        var resolver = CreateResolver(CredentialHostAllowlist.Empty);

        resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        var denied = resolver.Denials.Single();
        await Assert.That(denied.Ecosystem).IsEqualTo(NuGetEcosystem.Key);
        await Assert.That(denied.FeedUrl).IsEqualTo(FeedUrl);
        await Assert.That(denied.Denial.Host).IsEqualTo("nuget.acme.internal")
            .Because("the warning is only a log line; the scan's output needs the host and the file that named it");
        await Assert.That(denied.Denial.DeclaringConfigPath).Contains("nuget.config");
        await Assert.That(denied.Denial.Reason).IsEqualTo(CredentialTrustDenial.UntrustedHost);
    }

    [Test]
    public async Task Resolve_WhenNothingIsRefused_RecordsNothing()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "root-secret");
        var resolver = CreateResolver();

        resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(resolver.Denials).IsEmpty();
    }

    [Test]
    public async Task Resolve_TheSameRefusedFeedTwice_RecordsOneRefusal()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "repo-secret");
        var resolver = CreateResolver(CredentialHostAllowlist.Empty);

        resolver.Resolve(NuGetEcosystem.Key, FeedUrl);
        resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(resolver.Denials).Count().IsEqualTo(1)
            .Because("many integrations share one feed, and the report names hosts, not attempts");
    }

    [Test]
    public async Task Resolve_CachesResolvedCredential_AcrossConfigDeletion()
    {
        WriteNuGetConfig(relativeDirectory: ".", password: "cached-secret");
        var resolver = CreateResolver();

        var first = resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        File.Delete(Path.Combine(_repoRoot, "nuget.config"));
        var second = resolver.Resolve(NuGetEcosystem.Key, FeedUrl);

        await Assert.That(first.Token).IsEqualTo("cached-secret");
        await Assert.That(second.Token).IsEqualTo("cached-secret")
            .Because("a feed resolves to one credential per run, so deleting the config must not change the second result");
    }

    [Test]
    public async Task ResolveForAsync_FeedAlreadyResolved_DoesNotReadOccurrencesAgain()
    {
        var readIds = new List<Guid>();
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences = (id, _) =>
        {
            readIds.Add(id);
            return Task.FromResult<IReadOnlyList<OccurrenceRecord>>([]);
        };
        var resolver = CreateResolver();
        var entry = new InventoryEntry
        {
            Ecosystem = NuGetEcosystem.Key,
            Identifier = "Polly",
            ResolvedFeedUrl = FeedUrl,
            DiscoveredAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        await resolver.ResolveForAsync(entry, listOccurrences, CancellationToken.None);
        var sameFeed = entry with { Id = Guid.CreateVersion7() };
        await resolver.ResolveForAsync(sameFeed, listOccurrences, CancellationToken.None);

        await Assert.That(readIds).IsEquivalentTo([entry.Id])
            .Because("scan asks twice per entry and many entries share a feed, so only the first ask reads the directories");
    }
    [Test]
    public async Task ResolveFeedsAsync_OnlyOneIntegrationSeesTheNestedConfig_EveryIntegrationGetsItsCredential()
    {
        WriteNuGetConfig(relativeDirectory: "src/b", password: "nested-secret");
        var a = Entry("Acme.A");
        var b = Entry("Acme.B");
        var manifests = new Dictionary<Guid, string> { [a.Id] = "src/a/A.csproj", [b.Id] = "src/b/B.csproj" };
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences = (id, _) =>
            Task.FromResult<IReadOnlyList<OccurrenceRecord>>(
                [new OccurrenceRecord { IntegrationId = id, ManifestPath = manifests[id], IsFrozen = false }]);
        var resolver = CreateResolver();

        await resolver.ResolveFeedsAsync([a, b], listOccurrences, CancellationToken.None);
        var forA = await resolver.ResolveForAsync(a, listOccurrences, CancellationToken.None);

        await Assert.That(forA.Token).IsEqualTo("nested-secret")
            .Because("the feed is cached once per run, so it is resolved from every integration's directories");
    }

    [Test]
    public async Task ResolveFeedsAsync_OneFeedFails_StillResolvesTheOthers()
    {
        WriteNuGetConfig(relativeDirectory: "src/b", password: "nested-secret");
        var broken = Entry("Acme.A") with { ResolvedFeedUrl = "https://broken.acme.internal/v3/index.json" };
        var b = Entry("Acme.B");
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences = (id, _) =>
            id == broken.Id
                ? Task.FromException<IReadOnlyList<OccurrenceRecord>>(new IOException("database is locked"))
                : Task.FromResult<IReadOnlyList<OccurrenceRecord>>(
                    [new OccurrenceRecord { IntegrationId = id, ManifestPath = "src/b/B.csproj", IsFrozen = false }]);
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> unreadable = (_, _) =>
            Task.FromException<IReadOnlyList<OccurrenceRecord>>(new InvalidOperationException("read again"));
        var resolver = CreateResolver();

        await resolver.ResolveFeedsAsync([broken, b], listOccurrences, CancellationToken.None);
        var forB = await resolver.ResolveForAsync(b, unreadable, CancellationToken.None);

        await Assert.That(forB.Token).IsEqualTo("nested-secret")
            .Because("one feed's failure is left to that feed's own packages, so the scan goes on");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ResolveForAsync_AfterTheFeedFailed_EachIntegrationSearchesItsOwnDirectories(bool nestedFirst)
    {
        WriteNuGetConfig(relativeDirectory: "src/b", password: "nested-secret");
        var a = Entry("Acme.A");
        var b = Entry("Acme.B");
        var manifests = new Dictionary<Guid, string> { [a.Id] = "src/a/A.csproj", [b.Id] = "src/b/B.csproj" };
        var reads = 0;
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> failsOnce = (id, _) =>
            Interlocked.Increment(ref reads) == 1
                ? Task.FromException<IReadOnlyList<OccurrenceRecord>>(new IOException("database is locked"))
                : Task.FromResult<IReadOnlyList<OccurrenceRecord>>(
                    [new OccurrenceRecord { IntegrationId = id, ManifestPath = manifests[id], IsFrozen = false }]);
        var resolver = CreateResolver();
        await resolver.ResolveFeedsAsync([a, b], failsOnce, CancellationToken.None);

        var (first, second) = nestedFirst ? (b, a) : (a, b);
        var forFirst = await resolver.ResolveForAsync(first, failsOnce, CancellationToken.None);
        var forSecond = await resolver.ResolveForAsync(second, failsOnce, CancellationToken.None);

        var forB = nestedFirst ? forFirst : forSecond;
        var forA = nestedFirst ? forSecond : forFirst;
        await Assert.That(forB.Token).IsEqualTo("nested-secret");
        await Assert.That(forA).IsEqualTo(AuthCredential.None)
            .Because("after the feed-wide pass failed, no integration's answer is kept for the others");
    }

    [Test]
    public async Task ResolveFeedsAsync_TheReaderThrows_ReadsAgainForEachIntegration()
    {
        var reader = new ThrowingReader();
        var resolver = new FeedCredentialResolver(_workspace, [reader], NullLogger<FeedCredentialResolver>.Instance);
        var a = Entry("Acme.A");
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> noOccurrences = (_, _) =>
            Task.FromResult<IReadOnlyList<OccurrenceRecord>>([]);

        await resolver.ResolveFeedsAsync([a], noOccurrences, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(
            () => resolver.ResolveForAsync(a, noOccurrences, CancellationToken.None));

        await Assert.That(reader.Calls).IsEqualTo(2)
            .Because("a failed read is not kept, so the integration's own scan reads again and fails on its own");
    }

    [Test]
    public async Task ResolveFeedsAsync_Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences = (_, ct) =>
            Task.FromCanceled<IReadOnlyList<OccurrenceRecord>>(ct);

        await Assert.ThrowsAsync<TaskCanceledException>(
            () => CreateResolver().ResolveFeedsAsync([Entry("Acme.A")], listOccurrences, cancelled.Token));
    }

    private sealed class ThrowingReader : IFeedCredentialReader
    {
        public int Calls { get; private set; }

        public string Ecosystem => NuGetEcosystem.Key;

        public CredentialScheme PromptScheme => CredentialScheme.BasicPassword;

        public CredentialResolution Resolve(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot)
        {
            Calls++;
            throw new InvalidDataException("nuget.config is not valid XML");
        }

        public SuggestedCredential? Suggest(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot) =>
            null;
    }

    private static InventoryEntry Entry(string identifier) => new()
    {
        Id = Guid.CreateVersion7(),
        Ecosystem = NuGetEcosystem.Key,
        Identifier = identifier,
        ResolvedFeedUrl = FeedUrl,
        DiscoveredAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };
}
