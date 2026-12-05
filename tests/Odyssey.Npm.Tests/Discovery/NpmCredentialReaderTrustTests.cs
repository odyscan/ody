using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.Npm.Discovery.Tests.NpmCredentialReaderSetup;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmCredentialReaderTrustTests
{
    [Test]
    public async Task ResolveCredential_ForAHostNamedByAnAncestorNpmrc_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-token").Because("out-of-repo config is the user's own: naming a host there is the user intending it");
    }

    [Test]
    public async Task ResolveCredential_ForAHostNamedOnlyByTheUsersRegistryLine_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "registry=https://npm.company.com/",
            [InRepoNpmrc] = "//npm.company.com/:_authToken=repo-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("repo-token").Because("a host named only on a registry= line also counts as the user's own");
    }

    [Test]
    public async Task ResolveCredential_ForARepoDeclaredHostOnTheAllowlist_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoNpmrc] = "//npm.company.com/:_authToken=repo-token"
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["npm.company.com"]));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("repo-token");
    }

    [Test]
    public async Task ResolveCredential_WithBareGlobalTokenForAnUnnamedHost_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "_authToken=global-token",
            [InRepoNpmrc] = "registry=https://evil.example/"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "https://evil.example/", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("the global token is bound to no host, so it vouches for none; else a repository could reroute registry= and get it sent to its own host");
    }

    [Test]
    public async Task ResolveCredential_WithBareGlobalTokenForAUserNamedHost_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = """
                registry=https://npm.company.com/
                _authToken=global-token
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("global-token");
    }

    [Test]
    public async Task ResolveCredential_PrefersTheUsersValueOverTheRepositorys()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoNpmrc] = "//npm.company.com/:_authToken=repo-token",
            [UserNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-token");
    }

    [Test]
    public async Task ResolveCredential_RepositoryCannotOutbidTheUserWithALongerRegistryKey()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoNpmrc] = "//npm.company.com/api/npm/:_authToken=${AWS_SECRET_ACCESS_KEY}",
            [UserNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(
            files, userConfigDirectory: "home", env: ("AWS_SECRET_ACCESS_KEY", "aws-secret"));

        var credential = reader.ResolveCredential(Repo, "https://npm.company.com/api/npm/", Repo);

        await Assert.That(credential.Token).IsEqualTo("user-token").Because("the repository's longer key would win the longest-prefix match and pick which of the user's variables reaches a trusted host");
    }

    [Test]
    public async Task ResolveCredential_WithinTheOutOfRepoTier_TheNearestFileStillWins()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=ancestor-token",
            [UserNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("ancestor-token");
    }

    [Test]
    public async Task ResolveCredential_WithinTheOutOfRepoTier_TheNearestBasicAuthStillWins()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={Base64("ci:ancestor-pass")}",
            [UserNpmrc] = $"//npm.company.com/:_auth={Base64("ci:user-pass")}"
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("ancestor-pass");
    }

    [Test]
    public async Task ResolveCredential_OverCleartextToAnImplicitlyTrustedHost_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//nexus.corp/:_authToken=user-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "http://nexus.corp/", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_OverCleartextToASchemeQualifiedAllowlistedHost_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//nexus.corp/:_authToken=user-token"
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["http://nexus.corp"]));

        var credential = reader.ResolveCredential(Repo, "http://nexus.corp/", Repo);

        await Assert.That(credential.Token).IsEqualTo("user-token");
    }

    [Test]
    public async Task ResolveCredential_ToLoopbackDeclaredOnlyByTheRepositorysOwnNpmrc_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoNpmrc] = "//localhost:4873/:_authToken=${AWS_SECRET_ACCESS_KEY}"
        };
        var reader = CreateReader(files, env: ("AWS_SECRET_ACCESS_KEY", "real-secret"));

        var credential = reader.ResolveCredential(Repo, "http://localhost:4873/", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("on a CI runner something usually listens on a local port, so loopback may skip TLS but is not trusted");
    }

    [Test]
    public async Task ResolveCredential_ToLoopbackOverCleartextWithATrustRoute_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//localhost:4873/:_authToken=local-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "http://localhost:4873/", Repo);

        await Assert.That(credential.Token).IsEqualTo("local-token").Because("the developer's own .npmrc names it, so the local dev registry still authenticates over http");
    }

    [Test]
    public async Task ResolveCredential_WithAnUnparsableFeedUrl_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "_authToken=global-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "not a url", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_ForAHostNamedOnlyByTheUsersScopedRegistryLine_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "@acme:registry=https://npm.company.com/",
            [InRepoNpmrc] = "//npm.company.com/:_authToken=repo-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("repo-token").Because("'@scope:registry=' is the ordinary shape of a private feed, so it must vouch for its host like registry= does");
    }

    [Test]
    public async Task ResolveCredential_ForAKeyNpmDoesNotTreatAsARegistryLine_DoesNotVouchForTheHost()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "foo:registry=https://evil.example/",
            [InRepoNpmrc] = "//evil.example/:_authToken=${GITHUB_TOKEN}"
        };
        var reader = CreateReader(files, env: ("GITHUB_TOKEN", "ghp_realsecret"));

        var credential = reader.ResolveCredential(Repo, "https://evil.example/", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("npm ignores 'foo:registry' without the '@', so it must not count as the user naming the host");
    }

    [Test]
    [Arguments("http://127.0.0.1:4873/")]
    [Arguments("http://[::1]:4873/")]
    public async Task ResolveCredential_ToLoopbackByAddress_IsExemptFromTlsJustAsLocalhostIs(string feedUrl)
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"{StripScheme(feedUrl)}:_authToken=local-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, feedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("local-token");

        static string StripScheme(string url) => url[url.IndexOf("//", StringComparison.Ordinal)..].TrimEnd('/');
    }

    [Test]
    public async Task ResolveCredential_WithAnEmptyRepositoryRoot_Throws()
    {
        var reader = CreateReader(new Dictionary<string, string>());

        await Assert.That(() => reader.ResolveCredential(Repo, FeedUrl, string.Empty))
            .Throws<ArgumentException>().Because("a silent default would put every config on the trusted side");
    }
}
