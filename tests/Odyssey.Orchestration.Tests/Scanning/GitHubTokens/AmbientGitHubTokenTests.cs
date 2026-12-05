using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning.GitHubTokens;

public sealed class AmbientGitHubTokenTests
{
    [Test]
    public async Task Read_NeitherVariableSet_IsAnonymous()
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), ghCliLookup: StubGhCli.None);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task Read_GithubTokenSet_IsBearer()
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(("GITHUB_TOKEN", "ghp_abc")), ghCliLookup: StubGhCli.None);

        await Assert.That(credential.Token).IsEqualTo("ghp_abc");
        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
    }

    [Test]
    public async Task Read_OnlyGhTokenSet_FallsBackToIt()
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(("GH_TOKEN", "gho_xyz")), ghCliLookup: StubGhCli.None);

        await Assert.That(credential.Token).IsEqualTo("gho_xyz");
    }

    [Test]
    public async Task Read_BothSet_GithubTokenWins()
    {
        var credential = await AmbientGitHubToken.ReadAsync(
            StubEnvironment.With(("GH_TOKEN", "gho_xyz"), ("GITHUB_TOKEN", "ghp_abc")), ghCliLookup: StubGhCli.None);

        await Assert.That(credential.Token).IsEqualTo("ghp_abc");
    }

    [Test]
    public async Task Read_BlankValue_IsSkipped()
    {
        var credential = await AmbientGitHubToken.ReadAsync(
            StubEnvironment.With(("GITHUB_TOKEN", "  "), ("GH_TOKEN", "gho_xyz")), ghCliLookup: StubGhCli.None);

        await Assert.That(credential.Token).IsEqualTo("gho_xyz");
    }

    [Test]
    public async Task Read_LogsTheVariableName_NeverTheValue()
    {
        var logger = new CapturingLogger();

        await AmbientGitHubToken.ReadAsync(StubEnvironment.With(("GH_TOKEN", "gho_secret")), logger, StubGhCli.None);

        var line = logger.Messages(LogLevel.Debug).Single();
        await Assert.That(line).Contains("GH_TOKEN");
        await Assert.That(line).DoesNotContain("gho_secret");
    }

    [Test]
    public async Task Read_Unset_LogsNothing()
    {
        var logger = new CapturingLogger();

        await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), logger, StubGhCli.None);

        await Assert.That(logger.Entries).IsEmpty();
    }

    [Test]
    public async Task Read_NoVariableSet_FallsBackToTheGhCli()
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), ghCliLookup: _ => Task.FromResult<string?>("gho_from_gh"));

        await Assert.That(credential.Token).IsEqualTo("gho_from_gh");
        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
    }

    [Test]
    public async Task Read_VariableSet_NeverAsksTheGhCli()
    {
        var asked = false;

        var credential = await AmbientGitHubToken.ReadAsync(
            StubEnvironment.With(("GITHUB_TOKEN", "ghp_abc")),
            ghCliLookup: _ =>
            {
                asked = true;
                return Task.FromResult<string?>("gho_from_gh");
            });

        await Assert.That(credential.Token).IsEqualTo("ghp_abc");
        await Assert.That(asked).IsFalse();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Read_GhCliGivesNothing_IsAnonymous(string? ghToken)
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), ghCliLookup: _ => Task.FromResult(ghToken));

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task Read_GhCliToken_IsTrimmed()
    {
        var credential = await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), ghCliLookup: _ => Task.FromResult<string?>("  gho_from_gh\n"));

        await Assert.That(credential.Token).IsEqualTo("gho_from_gh");
    }

    [Test]
    public async Task Read_GhCliToken_LogsTheSourceNeverTheValue()
    {
        var logger = new CapturingLogger();

        await AmbientGitHubToken.ReadAsync(StubEnvironment.With(), logger, _ => Task.FromResult<string?>("gho_secret"));

        var line = logger.Messages(LogLevel.Debug).Single();
        await Assert.That(line).Contains(GhCliToken.SourceName);
        await Assert.That(line).DoesNotContain("gho_secret");
    }

    private static readonly AuthCredential Ambient = new("ghp_abc", CredentialScheme.BearerToken);

    [Test]
    [Arguments("https://github.com/App-vNext/Polly")]
    [Arguments("https://api.github.com/repos/App-vNext/Polly/releases")]
    [Arguments("https://raw.githubusercontent.com/App-vNext/Polly/HEAD/CHANGELOG.md")]
    public async Task ForGitHubSource_GitHubUrl_KeepsTheToken(string url)
    {
        var credential = Ambient.ForGitHubSource(url);

        await Assert.That(credential).IsEqualTo(Ambient);
    }

    [Test]
    [Arguments("https://gitlab.com/group/project")]
    [Arguments("https://example.com/CHANGELOG.md")]
    [Arguments("https://npm.pkg.github.com/")]
    public async Task ForGitHubSource_NonGitHubUrl_IsAnonymous(string url)
    {
        var credential = Ambient.ForGitHubSource(url);

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task ForGitHubSource_NoAmbientToken_StaysAnonymous()
    {
        var credential = AuthCredential.None.ForGitHubSource("https://github.com/App-vNext/Polly");

        await Assert.That(credential).IsEqualTo(AuthCredential.None);
    }

    [Test]
    public async Task Reader_ReadsTheEnvironmentOnce()
    {
        var reads = 0;
        var reader = new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: name =>
            {
                reads++;
                return name == "GITHUB_TOKEN" ? "ghp_abc" : null;
            },
            ghCliLookup: StubGhCli.None);

        _ = await reader.GetCredentialAsync();
        _ = await reader.GetCredentialAsync();

        await Assert.That((await reader.GetCredentialAsync()).Token).IsEqualTo("ghp_abc");
        await Assert.That(reads).IsEqualTo(1);
    }

    [Test]
    public async Task Reader_CredentialNeverRead_AsksNothing()
    {
        var asked = false;

        _ = new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: _ =>
            {
                asked = true;
                return null;
            },
            ghCliLookup: StubGhCli.None);

        await Assert.That(asked).IsFalse()
            .Because("the last step of the chain starts a process, so building a reader must not ask for a credential");
    }

    [Test]
    public async Task Reader_NoVariableSet_TakesTheGhCliToken()
    {
        var reader = new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: StubEnvironment.With(), ghCliLookup: _ => Task.FromResult<string?>("gho_from_gh"));

        await Assert.That((await reader.GetCredentialAsync()).Token).IsEqualTo("gho_from_gh");
    }
}
