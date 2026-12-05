using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetCredentialReaderSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetCredentialReaderSuggestTests
{
    [Test]
    public async Task Suggest_FromTheUsersConfig_OffersThePasswordWithItsUsernameAndFile()
    {
        var reader = CreateReader(
            new Dictionary<string, string>
            {
                [UserConfig] = """
                    <configuration>
                      <packageSources><add key="company" value="https://pkgs.company.com/nuget/v3/index.json" /></packageSources>
                      <packageSourceCredentials>
                        <company>
                          <add key="Username" value="svc" />
                          <add key="ClearTextPassword" value="%FEED_PAT%" />
                        </company>
                      </packageSourceCredentials>
                    </configuration>
                    """
            },
            userConfigDirectory: "home",
            env: ("FEED_PAT", "user-pat"));

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion!.Credential.Token).IsEqualTo("user-pat");
        await Assert.That(suggestion.Credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(suggestion.Credential.Username).IsEqualTo("svc");
        await Assert.That(suggestion.ConfigPath).Contains("NuGet.Config").Because("a suggestion may be saved and reused, so it reads the user config only");
        await Assert.That(suggestion.EnvironmentReference).IsEqualTo("%FEED_PAT%");
    }

    [Test]
    public async Task Suggest_ForAUserCredentialWhoseUrlOnlyTheRepositoryNames_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string>
            {
                [InRepoConfig] = """
                    <configuration>
                      <packageSources><add key="company" value="https://pkgs.company.com/nuget/v3/index.json" /></packageSources>
                    </configuration>
                    """,
                [UserConfig] = """
                    <configuration>
                      <packageSourceCredentials>
                        <company><add key="ClearTextPassword" value="user-pat" /></company>
                      </packageSourceCredentials>
                    </configuration>
                    """
            },
            userConfigDirectory: "home");

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull().Because("NuGet merges these by source name, so the repository would pick where the user token goes");
    }

    [Test]
    public async Task Suggest_ForACredentialTheRepositoryDeclares_OffersNothingEvenOnTheAllowlist()
    {
        var reader = CreateReader(
            new Dictionary<string, string>
            {
                [InRepoConfig] = """
                    <configuration>
                      <packageSources><add key="company" value="https://pkgs.company.com/nuget/v3/index.json" /></packageSources>
                      <packageSourceCredentials>
                        <company><add key="ClearTextPassword" value="repo-pat" /></company>
                      </packageSourceCredentials>
                    </configuration>
                    """
            },
            allowlist: CredentialHostAllowlist.Parse(["pkgs.company.com"]));

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_ForAnEncryptedPassword_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [UserConfig] = UserConfigFor(FeedUrl, """<add key="Password" value="AQAAANCMnd8B" />""") },
            userConfigDirectory: "home");

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_ForAnUnsetEnvironmentReference_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [UserConfig] = UserConfigFor(FeedUrl, """<add key="ClearTextPassword" value="%FEED_PAT%" />""") },
            userConfigDirectory: "home");

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_WithAnUnparsableFeedUrl_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [UserConfig] = UserConfigFor("not a url", """<add key="ClearTextPassword" value="user-pat" />""") },
            userConfigDirectory: "home");

        var suggestion = reader.Suggest(Repo, "not a url", Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_ForAPlainHttpFeed_OffersNothing()
    {
        const string httpFeed = "http://pkgs.company.com/nuget/v3/index.json";
        var reader = CreateReader(
            new Dictionary<string, string> { [UserConfig] = UserConfigFor(httpFeed, """<add key="ClearTextPassword" value="user-pat" />""") },
            userConfigDirectory: "home");

        var suggestion = reader.Suggest(Repo, httpFeed, Repo);

        await Assert.That(suggestion).IsNull().Because("the token would be saved and reused over plain http");
    }

    private static string UserConfigFor(string feedUrl, string credentialEntry) => $"""
        <configuration>
          <packageSources><add key="company" value="{feedUrl}" /></packageSources>
          <packageSourceCredentials><company>{credentialEntry}</company></packageSourceCredentials>
        </configuration>
        """;
}
