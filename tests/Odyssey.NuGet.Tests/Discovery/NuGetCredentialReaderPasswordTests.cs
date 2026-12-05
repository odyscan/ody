using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetCredentialReaderSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetCredentialReaderPasswordTests
{
    [Test]
    public async Task ResolveCredential_WithAnUnparsableFeedUrl_ReturnsNone()
    {
        var reader = CreateReader(new Dictionary<string, string>());

        var credential = reader.ResolveCredential(Repo, "not a url", Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithClearTextPassword_ReturnsBasicPassword()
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
                      <add key="Username" value="ci" />
                      <add key="ClearTextPassword" value="s3cret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithEnvInterpolatedPassword_ResolvesFromEnvironment()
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
                      <add key="Username" value="ci" />
                      <add key="ClearTextPassword" value="%NUGET_PAT%" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files, env: ("NUGET_PAT", "from-env"));

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BasicPassword);
        await Assert.That(credential.Token).IsEqualTo("from-env");
    }

    [Test]
    public async Task ResolveCredential_WithUnsetEnvVariable_ReturnsNone()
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
                      <add key="ClearTextPassword" value="%NUGET_PAT%" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithClearTextPassword_CarriesConfiguredUsername()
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
                      <add key="Username" value="ci" />
                      <add key="ClearTextPassword" value="s3cret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Username).IsEqualTo("ci");
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_ForDisabledSource_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                  </packageSources>
                  <disabledPackageSources>
                    <add key="internal" value="true" />
                  </disabledPackageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="s3cret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_PasswordContainingBraceLiteral_IsNotMistakenForEnvReference()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $$"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{{FeedUrl}}" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="p${ass}word" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("p${ass}word").Because("NuGet only interpolates %VAR%");
    }

    [Test]
    public async Task ResolveCredential_UsernameWithUnsetEnvReference_SendsEmptyUsernameButKeepsPassword()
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
                      <add key="Username" value="%MISSING_USER%" />
                      <add key="ClearTextPassword" value="s3cret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Username).IsEqualTo(string.Empty);
        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }

    [Test]
    public async Task ResolveCredential_WithEncryptedPasswordOnly_ReturnsNone()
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
                      <add key="Username" value="ci" />
                      <add key="Password" value="AQAAANCMnd8BFdERjHoAwE..." />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithNoCredentialsForFeed_ReturnsNone()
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
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ResolveCredential_WithCredentialsForDifferentFeed_ReturnsNone()
    {
        var files = new Dictionary<string, string>
        {
            [AncestorConfig] = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="{FeedUrl}" />
                    <add key="other" value="https://other.example.com/v3/index.json" />
                  </packageSources>
                  <packageSourceCredentials>
                    <other>
                      <add key="ClearTextPassword" value="not-this-one" />
                    </other>
                  </packageSourceCredentials>
                </configuration>
                """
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
            [AncestorConfig] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="internal" value="https://pkgs.company.com/nuget/v3/index.json/" />
                  </packageSources>
                  <packageSourceCredentials>
                    <internal>
                      <add key="ClearTextPassword" value="s3cret" />
                    </internal>
                  </packageSourceCredentials>
                </configuration>
                """
        };
        var reader = CreateReader(files);

        var credential = reader.ResolveCredential(Repo, FeedUrl, Repo);

        await Assert.That(credential.Token).IsEqualTo("s3cret");
    }
}
