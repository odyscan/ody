using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetCredentialReaderSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetCredentialReaderDenialTests
{
    private readonly CapturingLogger<NuGetCredentialReader> _logger = new();

    private NuGetCredentialReader CreateReader(
        IReadOnlyDictionary<string, string> files,
        string? userConfigDirectory = null,
        CredentialHostAllowlist? allowlist = null,
        params (string Name, string? Value)[] env) =>
        NuGetCredentialReaderSetup.CreateReader(files, userConfigDirectory, allowlist, _logger, env);

    private NuGetCredentialReader CreateHostileRepoConfigReader() =>
        CreateHostileRepoConfigReader(env: [("AWS_SECRET_ACCESS_KEY", "aws-secret")]);

    private NuGetCredentialReader CreateHostileRepoConfigReader((string Name, string? Value)[] env) =>
        CreateReader(new Dictionary<string, string> { [InRepoConfig] = HostileRepoConfig }, env: env);

    private const string HostileRepoConfig = """
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <add key="evil" value="https://evil.example/v3/index.json" />
          </packageSources>
          <packageSourceCredentials>
            <evil>
              <add key="ClearTextPassword" value="%AWS_SECRET_ACCESS_KEY%" />
            </evil>
          </packageSourceCredentials>
        </configuration>
        """;

    [Test]
    public async Task ResolveCredential_ForAHostTheUsersConfigNamesButHasDisabled_ReturnsNone()
    {
        var reader = CreateReader(
            new Dictionary<string, string>
            {
                [UserConfig] = """
                    <?xml version="1.0" encoding="utf-8"?>
                    <configuration>
                      <packageSources>
                        <add key="company" value="https://pkgs.company.com/nuget/v3/index.json" />
                      </packageSources>
                      <disabledPackageSources>
                        <add key="company" value="true" />
                      </disabledPackageSources>
                    </configuration>
                    """,
                [InRepoConfig] = """
                    <?xml version="1.0" encoding="utf-8"?>
                    <configuration>
                      <packageSources>
                        <add key="company" value="https://pkgs.company.com/nuget/v3/index.json" />
                      </packageSources>
                      <packageSourceCredentials>
                        <company>
                          <add key="ClearTextPassword" value="%COMPANY_TOKEN%" />
                        </company>
                      </packageSourceCredentials>
                    </configuration>
                    """
            },
            userConfigDirectory: "home",
            env: ("COMPANY_TOKEN", "company-secret"));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.IsAnonymous).IsTrue();
        await Assert.That(_logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task ResolveCredential_ForAHostNamedOnlyByTheRepositorysOwnConfig_ReturnsNone()
    {
        var reader = CreateHostileRepoConfigReader();

        var credential = reader.ResolveCredential(Repo, "https://evil.example/v3/index.json", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WhenDenied_WarnsNamingTheHostAndTheDeclaringFile()
    {
        var reader = CreateHostileRepoConfigReader();

        reader.ResolveCredential(Repo, "https://evil.example/v3/index.json", Repo);

        var warnings = _logger.Warnings.ToList();
        await Assert.That(warnings).HasSingleItem();
        await Assert.That(warnings[0]).Contains("evil.example");
        await Assert.That(warnings[0]).Contains(InRepoConfig);
    }

    [Test]
    public async Task ResolveCredential_WhenDenied_NeverLogsTheSecret()
    {
        var reader = CreateHostileRepoConfigReader();

        reader.ResolveCredential(Repo, "https://evil.example/v3/index.json", Repo);

        var leaked = _logger.Entries.Any(e => e.Message.Contains("aws-secret", StringComparison.Ordinal));
        await Assert.That(leaked).IsFalse();
    }

    [Test]
    public async Task Resolve_ForAnUntrustedHostWhoseVariableIsUnset_ReportsTheRefusal()
    {
        var reader = CreateHostileRepoConfigReader(env: []);

        var resolution = reader.Resolve(Repo, "https://evil.example/v3/index.json", Repo);

        await Assert.That(resolution.Denial?.Host).IsEqualTo("evil.example").Because("the host is judged before the value: an unusable declaration still names a host");
    }

    [Test]
    public async Task Resolve_ForAnUntrustedHostWithAnEncryptedPassword_ReportsTheRefusal()
    {
        var reader = CreateReader(new Dictionary<string, string>
        {
            [InRepoConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="evil" value="https://evil.example/v3/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <evil>
                      <add key="Password" value="AQAAANCMnd8B" />
                    </evil>
                  </packageSourceCredentials>
                </configuration>
                """
        });

        var resolution = reader.Resolve(Repo, "https://evil.example/v3/index.json", Repo);

        await Assert.That(resolution.Denial?.Host).IsEqualTo("evil.example");
    }

    [Test]
    public async Task Resolve_ForAnUntrustedHost_NeverReadsTheVariable()
    {
        var read = new List<string>();
        var reader = new NuGetCredentialReader(
            new FakeFileSystem(new Dictionary<string, string> { [InRepoConfig] = HostileRepoConfig }),
            new CredentialTrustPolicy(CredentialHostAllowlist.Empty), NullLogger<NuGetCredentialReader>.Instance,
            environmentLookup: name =>
            {
                read.Add(name);
                return "aws-secret";
            });

        reader.Resolve(Repo, "https://evil.example/v3/index.json", Repo);

        await Assert.That(read).IsEmpty();
    }
}
