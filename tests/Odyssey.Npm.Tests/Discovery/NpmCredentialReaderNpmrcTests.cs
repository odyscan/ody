using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.Npm.Discovery.Tests.NpmCredentialReaderSetup;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmCredentialReaderNpmrcTests
{
    [Test]
    public async Task Resolve_ForASecondFeedFromTheSameDirectory_ReadsTheConfigsOnlyOnce()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            [InRepoNpmrc] = "registry=https://npm.company.com/\n"
        });
        var reader = new NpmCredentialReader(
            fileSystem, new CredentialTrustPolicy(CredentialHostAllowlist.Empty), NullLogger<NpmCredentialReader>.Instance);

        reader.ResolveCredential(Repo, FeedUrl, Repo);
        reader.ResolveCredential(Repo, "https://npm.company.com/other/", Repo);

        await Assert.That(fileSystem.Reads).IsEqualTo(1).Because("a scan asks per feed and per manifest directory, so the files must be read once");
    }

    [Test]
    public async Task ResolveCredential_WithAuthToken_ReturnsBearerToken()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=abc123"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
        await Assert.That(credential.Token).IsEqualTo("abc123");
    }

    [Test]
    public async Task ResolveCredential_WithEnvInterpolatedAuthToken_ResolvesFromEnvironment()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=${NPM_TOKEN}"
        };
        var reader = CreateReader(files, env: ("NPM_TOKEN", "from-env"));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
        await Assert.That(credential.Token).IsEqualTo("from-env");
    }

    [Test]
    public async Task ResolveCredential_WithUnsetEnvVariable_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=${NPM_TOKEN}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithBasicAuth_DecodesPasswordIntoBasicPassword()
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("ci:s3cret"));
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={encoded}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithBasicAuth_CarriesUsernameAlongsidePassword()
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("ci:s3cret"));
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={encoded}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Username).IsEqualTo("ci");
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithBasicAuthEmptyPassword_ReturnsNone()
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("ci:"));
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={encoded}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("base64 of 'ci:' is a username with no password, so there is nothing to authenticate with");
    }

    [Test]
    public async Task ResolveCredential_WithBasicAuthWithoutAColon_TakesTheWholeValueAsThePassword()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={Base64("tokenonly")}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("tokenonly");
        await Assert.That(credential.Username).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ResolveCredential_WithBasicAuthEmptyUsername_ReadsThePasswordAfterTheColon()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"//npm.company.com/:_auth={Base64(":pass")}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("pass");
    }

    [Test]
    public async Task ResolveCredential_WithBareGlobalBasicAuthForAUserNamedHost_ReturnsBasicPassword()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"""
                registry=https://npm.company.com/
                _auth={Base64("ci:s3cret")}
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithAnEmptyAuthToken_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken="
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_ForAFeedUrlWithoutADoubleSlash_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "npm.company.com:443", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("'host:port' parses as an absolute URI whose scheme is the host, so it gets past the URL check");
    }

    [Test]
    public async Task ResolveCredential_WithEnvInterpolatedBasicAuthUnset_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_auth=${NPM_AUTH}"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_HostLevelTokenAuthenticatesDeeperFeedPath()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=host-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "https://npm.company.com/artifactory/api/npm/repo/", Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken).Because("Artifactory and Nexus feeds have this shape: a host-level token covers a feed URL with a path");
        await Assert.That(credential.Token).IsEqualTo("host-token");
    }

    [Test]
    public async Task ResolveCredential_MostSpecificRegistryPathWins()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = """
                //npm.company.com/:_authToken=host-token
                //npm.company.com/feed/:_authToken=feed-token
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "https://npm.company.com/feed/", Repo);

        await Assert.That(credential.Token).IsEqualTo("feed-token");
    }

    [Test]
    public async Task ResolveCredential_PrefersAuthTokenOverAuthForSameRegistry()
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes("ci:basic-pass"));
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = $"""
                //npm.company.com/:_auth={basic}
                //npm.company.com/:_authToken=bearer-token
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken).Because("_authToken wins even though _auth comes first");
        await Assert.That(credential.Token).IsEqualTo("bearer-token");
    }

    [Test]
    public async Task ResolveCredential_HostScopedInRepoTokenBeatsTheUsersBareGlobalToken()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "_authToken=global-npmjs-token",
            [InRepoNpmrc] = "//npm.company.com/:_authToken=corp-token"
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["npm.company.com"]));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("corp-token").Because("if the global key matched in the user's pass, the repository's host-scoped token could never be reached");
    }

    [Test]
    public async Task ResolveCredential_WithOnlyGlobalTokensOnBothSides_PrefersTheUsersOwn()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = """
                registry=https://npm.company.com/
                _authToken=user-global-token
                """,
            [InRepoNpmrc] = "_authToken=repo-global-token"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-global-token").Because("with neither side host-scoped, the user's own global token wins over the repository's");
    }

    [Test]
    public async Task ResolveCredential_HostScopedTokenBeatsGlobalToken()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = """
                _authToken=global-token
                //npm.company.com/:_authToken=scoped-token
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("scoped-token");
    }

    [Test]
    public async Task ResolveCredential_WithMalformedBasicAuth_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_auth=not-base64!!"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_MatchesFeedUrlIgnoringTrailingSlash()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//npm.company.com/:_authToken=abc123"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "https://npm.company.com", Repo);

        await Assert.That(credential.Token).IsEqualTo("abc123");
    }

    [Test]
    public async Task ResolveCredential_WithTokenForDifferentRegistry_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorNpmrc] = "//other.registry.com/:_authToken=abc123"
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_ReadsTokenFromUserNpmrc()
    {
        var files = new Dictionary<string, string>
        {
            [UserNpmrc] = "//npm.company.com/:_authToken=user-token"
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-token");
    }

    [Test]
    public async Task ResolveCredential_WithNoNpmrc_ReturnsNone()
    {
        var reader = CreateReader(new Dictionary<string, string>());

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }
}
