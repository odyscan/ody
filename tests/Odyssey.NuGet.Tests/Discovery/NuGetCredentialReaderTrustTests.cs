using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetCredentialReaderSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetCredentialReaderTrustTests
{
    [Test]
    public async Task ResolveCredential_ForAHostTheUsersConfigNamed_IsHonouredEvenWhenTheRepoDeclaresTheCredential()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                </configuration>
                """,
            [InRepoConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="repo-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("repo-secret").Because("the user packageSources makes the host trusted; the repository may then supply the value");
    }

    [Test]
    public async Task ResolveCredential_ForARepoDeclaredHostOnTheAllowlist_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="repo-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["pkgs.company.com"]));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("repo-secret");
    }

    [Test]
    public async Task ResolveCredential_ReadsCredentialFromTheUserLevelNuGetConfig()
    {
        var files = new Dictionary<string, string>
        {
            [UserConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="user-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-secret");
    }

    [Test]
    public async Task ResolveCredential_PrefersTheUsersValueOverTheRepositorys()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="repo-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """,
            [UserConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="user-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, userConfigDirectory: "home");

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-secret");
    }

    [Test]
    public async Task ResolveCredential_WhenTheUsersCredentialIsUnusable_DoesNotFallBackToTheRepositorys()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="%MISSING_PAT%" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """,
            [InRepoConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="repo-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("otherwise a repository could blank out the user variable and have its own value used");
    }

    [Test]
    public async Task ResolveCredential_OverCleartextToAnImplicitlyTrustedHost_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="nexus" value="http://nexus.corp:8081/repository/nuget/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <nexus>
                      <add key="ClearTextPassword" value="user-secret" />
                    </nexus>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(
            Repo, "http://nexus.corp:8081/repository/nuget/index.json", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_OverCleartextToASchemeQualifiedAllowlistedHost_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="nexus" value="http://nexus.corp:8081/repository/nuget/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <nexus>
                      <add key="ClearTextPassword" value="user-secret" />
                    </nexus>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["http://nexus.corp:8081"]));

        var credential = reader.ResolveCredential(
            Repo, "http://nexus.corp:8081/repository/nuget/index.json", Repo);

        await Assert.That(credential.Token).IsEqualTo("user-secret");
    }

    [Test]
    public async Task ResolveCredential_ToLoopbackOverCleartextWithATrustRoute_IsHonoured()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="local" value="http://localhost:5555/v3/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <local>
                      <add key="ClearTextPassword" value="local-secret" />
                    </local>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, "http://localhost:5555/v3/index.json", Repo);

        await Assert.That(credential.Token).IsEqualTo("local-secret").Because("loopback is exempt from TLS, not from trust, so the developer config names it");
    }

    [Test]
    public async Task ResolveCredential_ToLoopbackDeclaredOnlyByTheRepositorysOwnConfig_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="local" value="http://localhost:5555/v3/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <local>
                      <add key="ClearTextPassword" value="%AWS_SECRET_ACCESS_KEY%" />
                    </local>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, env: ("AWS_SECRET_ACCESS_KEY", "real-secret"));

        var credential = reader.ResolveCredential(Repo, "http://localhost:5555/v3/index.json", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("on a CI runner or devcontainer, a sidecar on a local port could receive the credential");
    }
}
