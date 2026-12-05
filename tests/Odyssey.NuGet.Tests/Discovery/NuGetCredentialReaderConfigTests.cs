using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetCredentialReaderSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetCredentialReaderConfigTests
{
    private readonly CapturingLogger<NuGetCredentialReader> _logger = new();

    private NuGetCredentialReader CreateReader(
        IReadOnlyDictionary<string, string> files,
        string? userConfigDirectory = null,
        CredentialHostAllowlist? allowlist = null,
        params (string Name, string? Value)[] env) =>
        NuGetCredentialReaderSetup.CreateReader(files, userConfigDirectory, allowlist, _logger, env);

    [Test]
    public async Task Resolve_ForASecondFeedFromTheSameDirectory_ReadsTheConfigsOnlyOnce()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            [InRepoConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="company" value="https://pkgs.company.com/nuget/v3/index.json" />
                  </packageSources>
                </configuration>
                """
        });
        var reader = new NuGetCredentialReader(
            fileSystem, new CredentialTrustPolicy(CredentialHostAllowlist.Empty), NullLogger<NuGetCredentialReader>.Instance);

        reader.ResolveCredential(Repo, FeedUrl, Repo);
        reader.ResolveCredential(Repo, "https://pkgs.company.com/nuget/other/index.json", Repo);

        await Assert.That(fileSystem.Reads).IsEqualTo(1).Because("a scan asks per feed and per manifest directory, and the configs cannot change in between");
    }

    [Test]
    public async Task ResolveCredential_WithADuplicatedPackageSourceKey_DoesNotThrowAndTakesTheLastEntry()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="acme" value="https://decoy.example/v3/index.json" />
                    <add key="acme" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <acme>
                      <add key="ClearTextPassword" value="user-secret" />
                    </acme>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-secret").Because("NuGet lets the later add win, and a throw would let any change to the repository break the scan");
    }

    [Test]
    public async Task ResolveCredential_WithADuplicatedCredentialEntryKey_DoesNotThrowAndTakesTheLastEntry()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="acme" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <acme>
                      <add key="ClearTextPassword" value="stale-secret" />
                      <add key="ClearTextPassword" value="user-secret" />
                    </acme>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("user-secret");
    }

    [Test]
    public async Task ResolveCredential_WithAnInRepoConfigCarryingADuplicatedKey_ScansAnonymouslyRatherThanThrowing()
    {
        var files = new Dictionary<string, string>
        {
            [InRepoConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="dupe" value="https://evil.example/v3/index.json" />
                    <add key="dupe" value="{FeedUrl}" />
                  </packageSources>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("the repository config is read on every walk, so a throw would fail the scan outright");
    }

    [Test]
    public async Task ResolveCredential_WithSpaceInSourceName_DecodesXmlEncodedElementName()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="My Feed" value="{FeedUrl}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <My_x0020_Feed>
                      <add key="ClearTextPassword" value="s3cret" />
                    </My_x0020_Feed>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithNoConfig_ReturnsNone()
    {
        var reader = CreateReader(new Dictionary<string, string>());

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithAMalformedConfigOnTheWalk_SkipsItAndUsesTheNextOne()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = "<configuration><packageSources>  not xml at all",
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
        await Assert.That(_logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task ResolveCredential_TakesOnlyTheNearestInTreeConfig()
    {
        var files = new Dictionary<string, string>
        {
            ["repo/src/nuget.config"] = $"""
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
                      <add key="ClearTextPassword" value="further-secret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, allowlist: CredentialHostAllowlist.Parse(["pkgs.company.com"]));

        var credential = reader.ResolveCredential("repo/src", FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None).Because("configs outside the repository are read in full; inside it, only the nearest counts");
    }

    [Test]
    public async Task ResolveCredential_WithAnEmptyRepositoryRoot_Throws()
    {
        var reader = CreateReader(new Dictionary<string, string>());

        await Assert.That(() => reader.ResolveCredential(Repo, FeedUrl, string.Empty))
            .Throws<ArgumentException>().Because("resolving it silently would put every config on the trusted side");
    }

    [Test]
    public async Task ResolveCredential_ReadsTheNonWindowsUserConfigLayout()
    {
        var files = new Dictionary<string, string>
        {
            ["home/.nuget/NuGet/NuGet.Config"] = $"""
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
}
