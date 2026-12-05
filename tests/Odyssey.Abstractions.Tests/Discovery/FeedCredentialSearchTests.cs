using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Discovery;

/// <summary>
/// Runs against a fake ecosystem whose config is one <c>host=value</c> line per credential, with <c>*</c> as
/// a catch-all.
/// </summary>
public sealed class FeedCredentialSearchTests
{
    private const string Repo = "repo";
    private const string Feed = "https://feed.example/index.json";
    private const string InRepoConfig = "repo/feed.cfg";
    private const string AncestorConfig = "feed.cfg";

    private static readonly string[] FileNames = ["feed.cfg"];

    private int _secretReads;

    private FeedCredentialSearch<IReadOnlyList<CredentialConfigFile>> CreateSearch(
        Dictionary<string, string> files, params string[] allowlist)
    {
        var fileSystem = new FakeFileSystem(files);
        var walk = new CredentialConfigWalk<CredentialTiers<IReadOnlyList<CredentialConfigFile>>>(
            fileSystem, FileNames, () => fileSystem.ExistingPathsUnder("home", FileNames), Index, NullLogger.Instance);
        return new(
            walk,
            new CredentialTrustPolicy(CredentialHostAllowlist.Parse(allowlist)),
            (tier, feedUrl) => Find(tier, new Uri(feedUrl).Host),
            tier => Find(tier, "*"),
            EnvironmentReferenceSyntax.Brace,
            NullLogger.Instance);
    }

    private static CredentialTiers<IReadOnlyList<CredentialConfigFile>> Index(IReadOnlyList<CredentialConfigFile> files)
    {
        IReadOnlyList<CredentialConfigFile> outOfRepo = [.. files.Where(file => !file.RepositoryOwned)];
        return new(
            outOfRepo,
            [.. files.Where(file => file.RepositoryOwned)],
            outOfRepo.SelectMany(Lines).Select(line => line.Host).Where(host => host != "*")
                .ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private CredentialDeclaration? Find(IReadOnlyList<CredentialConfigFile> tier, string host) =>
        tier
            .SelectMany(file => Lines(file).Select(line => (file.Path, line.Host, line.Value)))
            .Where(line => line.Host == host)
            .Select(line => new CredentialDeclaration(line.Path, line.Value, () =>
            {
                _secretReads++;
                return line.Value.Length == 0 ? AuthCredential.None : new AuthCredential(line.Value, CredentialScheme.BearerToken);
            }))
            .FirstOrDefault();

    private static IEnumerable<(string Host, string Value)> Lines(CredentialConfigFile file) =>
        file.Content.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .Select(parts => (parts[0], parts[1]));

    [Test]
    public async Task Resolve_ForAHostOnlyTheRepositoryNames_RefusesIt()
    {
        var search = CreateSearch(new() { [InRepoConfig] = "feed.example=repo-token" });

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Denial?.DeclaringConfigPath).IsEqualTo(InRepoConfig);
        await Assert.That(resolution.Credential.IsAnonymous).IsTrue();
    }

    [Test]
    public async Task Resolve_ForAnUntrustedHost_ReadsNoSecret()
    {
        var search = CreateSearch(new() { [InRepoConfig] = "feed.example=repo-token" });

        search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(_secretReads).IsEqualTo(0);
    }

    [Test]
    public async Task Resolve_WhenBothTiersDeclare_TakesTheUsersOwn()
    {
        var search = CreateSearch(new()
        {
            [InRepoConfig] = "feed.example=repo-token",
            [AncestorConfig] = "feed.example=user-token",
        });

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("user-token");
    }

    [Test]
    public async Task Resolve_ForAHostTheUserTrusts_TakesTheRepositorysValue()
    {
        var search = CreateSearch(new() { [InRepoConfig] = "feed.example=repo-token" }, "feed.example");

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("repo-token");
    }

    [Test]
    public async Task Resolve_RanksACatchAllBelowBothTiers()
    {
        var search = CreateSearch(
            new() { [InRepoConfig] = "feed.example=repo-token", [AncestorConfig] = "*=global-token" },
            "feed.example");

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("repo-token");
    }

    [Test]
    public async Task Resolve_WithOnlyACatchAll_TakesIt()
    {
        var search = CreateSearch(new() { [AncestorConfig] = "*=global-token" }, "feed.example");

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("global-token");
    }

    [Test]
    public async Task Resolve_WhenBothTiersDeclareACatchAll_TakesTheUsersOwn()
    {
        var search = CreateSearch(
            new() { [InRepoConfig] = "*=repo-token", [AncestorConfig] = "*=user-token" },
            "feed.example");

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("user-token");
    }

    [Test]
    public async Task Resolve_WithOnlyTheRepositorysCatchAll_TakesItForATrustedHost()
    {
        var search = CreateSearch(new() { [InRepoConfig] = "*=repo-token" }, "feed.example");

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.Token).IsEqualTo("repo-token");
    }

    [Test]
    public async Task Resolve_WhenTheUsersDeclarationIsUnusable_DoesNotFallBackToTheRepositorys()
    {
        var search = CreateSearch(new()
        {
            [InRepoConfig] = "feed.example=repo-token",
            [AncestorConfig] = "feed.example=",
        });

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution.Credential.IsAnonymous).IsTrue();
        await Assert.That(resolution.Denial).IsNull();
    }

    [Test]
    public async Task Resolve_WithNothingDeclared_ReportsNothing()
    {
        var search = CreateSearch(new() { [AncestorConfig] = "other.example=token" });

        var resolution = search.Resolve(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(resolution).IsEqualTo(CredentialResolution.NotDeclared);
    }

    [Test]
    public async Task Suggest_OffersTheUsersOwnDeclaration()
    {
        var search = CreateSearch(new() { [AncestorConfig] = "feed.example=${FEED_TOKEN}" });

        var suggestion = search.Suggest(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(suggestion?.ConfigPath).IsEqualTo(AncestorConfig);
        await Assert.That(suggestion?.EnvironmentReference).IsEqualTo("${FEED_TOKEN}");
    }

    [Test]
    public async Task Suggest_NeverOffersTheRepositorysDeclaration()
    {
        var search = CreateSearch(new() { [InRepoConfig] = "feed.example=repo-token" }, "feed.example");

        var suggestion = search.Suggest(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_NeverOffersACatchAll()
    {
        var search = CreateSearch(new() { [AncestorConfig] = "*=global-token" });

        var suggestion = search.Suggest(Repo, Feed, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(suggestion).IsNull();
    }
}
