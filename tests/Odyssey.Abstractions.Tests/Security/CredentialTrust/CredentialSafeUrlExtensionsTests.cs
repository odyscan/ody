using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialSafeUrlExtensionsTests
{
    [Test]
    [Arguments("https://user:token@nexus.corp/repo/npm/", "https://nexus.corp/repo/npm/")]
    [Arguments("https://token@nexus.corp/repo/npm/", "https://nexus.corp/repo/npm/")]
    [Arguments("https://user:token@nexus.corp:8443/repo/", "https://nexus.corp:8443/repo/")]
    public async Task ToCredentialSafeUrl_WithUserInfo_RemovesIt(string url, string expected)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(expected);
    }

    [Test]
    public async Task ToCredentialSafeUrl_WithUserInfo_RetainsQueryAndPath()
    {
        await Assert.That("https://u:p@feed.corp/v3/index.json?take=1".ToCredentialSafeUrl())
            .IsEqualTo("https://feed.corp/v3/index.json?take=1");
    }

    [Test]
    [Arguments("https://api.nuget.org/v3/index.json")]
    [Arguments("https://registry.npmjs.org")]
    public async Task ToCredentialSafeUrl_WithoutUserInfo_IsUnchanged(string url)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(url);
    }

    [Test]
    [Arguments("not-a-url")]
    [Arguments("/v3/index.json")]
    [Arguments("")]
    public async Task ToCredentialSafeUrl_NotAnAbsoluteUriAndCarriesNoCredential_IsUnchanged(string url)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(url)
            .Because("a malformed URL is what a warning most needs to name");
    }

    [Test]
    public async Task ToCredentialSafeUrl_DoesNotLeakTheSecretAnywhereInTheResult()
    {
        var safe = "https://svc:s3cr3t@nexus.corp/repo/npm/".ToCredentialSafeUrl();

        await Assert.That(safe).DoesNotContain("s3cr3t");
        await Assert.That(safe).DoesNotContain("svc");
    }

    [Test]
    [Arguments("https://user:pa@ss@feed.corp/x", "https://feed.corp/x")]
    [Arguments("https://svc:p@ss w0rd@nexus.corp/repo/npm/", "https://nexus.corp/repo/npm/")]
    [Arguments("user:token@nexus.corp/repo", "nexus.corp/repo")]
    [Arguments("//user:token@nexus.corp/repo", "//nexus.corp/repo")]
    public async Task ToCredentialSafeUrl_CredentialThatDefeatsUriParsing_IsStillRemoved(
        string url, string expected)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(expected)
            .Because("Uri cannot parse these, so redaction through Uri would leak them whole");
    }

    [Test]
    [Arguments("https://user:pa@ss@feed.corp/x", "pa@ss")]
    [Arguments("user:token@nexus.corp/repo", "token")]
    [Arguments("https://feed.corp/v3/index.json?api-key=s3cr3t", "s3cr3t")]
    [Arguments("https://feed.corp/x?code=s3cr3t&sig=abc", "s3cr3t")]
    public async Task ToCredentialSafeUrl_FailsClosed_ForEveryCredentialShape(string url, string secret)
    {
        await Assert.That(url.ToCredentialSafeUrl()).DoesNotContain(secret);
    }

    [Test]
    [Arguments("https://feed.corp/v3/index.json?api-key=SECRET",
        "https://feed.corp/v3/index.json?api-key=REDACTED")]
    [Arguments("https://feed.corp/x?access_token=SECRET", "https://feed.corp/x?access_token=REDACTED")]
    [Arguments("https://feed.corp/x?private_token=SECRET", "https://feed.corp/x?private_token=REDACTED")]
    [Arguments("https://blob.core.windows.net/f?se=2026-01-01&sig=SECRET&sp=r",
        "https://blob.core.windows.net/f?se=2026-01-01&sig=REDACTED&sp=r")]
    [Arguments("https://feed.corp/x?take=1&password=SECRET",
        "https://feed.corp/x?take=1&password=REDACTED")]
    [Arguments("https://feed.corp/x?flag&token=SECRET", "https://feed.corp/x?flag&token=REDACTED")]
    public async Task ToCredentialSafeUrl_CredentialBearingQueryParameter_HasItsValueRedacted(
        string url, string expected)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(expected)
            .Because("these are the vendors' credential parameters: Azure Artifacts (sig), JFrog (access_token), GitLab (private_token), MyGet and Artifactory (api-key)");
    }

    [Test]
    [Arguments("https://feed.corp/v3/index.json?take=1")]
    [Arguments("https://feed.corp/search?q=lodash&prerelease=true")]
    public async Task ToCredentialSafeUrl_QueryWithoutACredential_IsUnchanged(string url)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(url);
    }

    [Test]
    public async Task ToCredentialSafeUrl_RedactsUserInfoAndQuerySecretTogether()
    {
        await Assert.That("https://u:p@feed.corp/v3/index.json?api-key=SECRET&take=1".ToCredentialSafeUrl())
            .IsEqualTo("https://feed.corp/v3/index.json?api-key=REDACTED&take=1");
    }

    [Test]
    public async Task ToCredentialSafeUrl_PreservesTheEscapingThatWasSent()
    {
        await Assert.That("https://u:p@feed.corp/pkg%2Fname%20x?q=a%2Fb".ToCredentialSafeUrl())
            .IsEqualTo("https://feed.corp/pkg%2Fname%20x?q=a%2Fb");
    }

    [Test]
    public async Task ToCredentialSafeUrl_FragmentIsPreserved()
    {
        await Assert.That("https://feed.corp/x?token=SECRET#frag".ToCredentialSafeUrl())
            .IsEqualTo("https://feed.corp/x?token=REDACTED#frag");
    }

    [Test]
    [Arguments("https://user:ab/cd@nexus.corp/repo/npm/", "https://nexus.corp/repo/npm/")]
    [Arguments("https://svc:a/b/c@nexus.corp:8443/repo/", "https://nexus.corp:8443/repo/")]
    [Arguments("https://user:p?w@feed.corp/x", "https://feed.corp/x")]
    [Arguments("https://user:p#w@feed.corp/x", "https://feed.corp/x")]
    [Arguments("https://user:a/b@c@nexus.corp/repo", "https://nexus.corp/repo")]
    [Arguments("https://:ab/cd@nexus.corp/x", "https://nexus.corp/x")]
    [Arguments("https://user:ab/cd@nexus.corp", "https://nexus.corp")]
    [Arguments("https://user:ab/cd@nexus.corp/@scope/pkg", "https://nexus.corp/@scope/pkg")]
    [Arguments("https://user:ab/cd@[::1]:8443/@scope/pkg", "https://[::1]:8443/@scope/pkg")]
    [Arguments("https://user:ab/cd@localhost/@scope/pkg", "https://localhost/@scope/pkg")]
    public async Task ToCredentialSafeUrl_PasswordContainingUrlDelimiters_IsStillRemoved(
        string url, string expected)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(expected)
            .Because("Base64 secrets often hold '/', and generated passwords '?' or '#', which end the authority early");
    }

    [Test]
    [Arguments("https://registry.npmjs.org/@angular/core")]
    [Arguments("https://registry.npmjs.org:8443/@angular/core")]
    [Arguments("https://registry.npmjs.org/@angular%2Fcore")]
    [Arguments("https://feed.corp/v3/flatcontainer/pkg/index.json?q=a@b")]
    public async Task ToCredentialSafeUrl_AtSignInThePathOrQuery_IsNotTreatedAsUserInfo(string url)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(url)
            .Because("an '@' in the path is ordinary, as in every npm scoped package");
    }

    [Test]
    public async Task ToCredentialSafeUrl_PasswordWithSlashes_KeepsTheHostAndPath()
    {
        var safe = "https://svc:aB/cD/eF@nexus.corp/repo/npm/pkg".ToCredentialSafeUrl();

        await Assert.That(safe).DoesNotContain("aB/cD/eF");
        await Assert.That(safe).Contains("nexus.corp");
        await Assert.That(safe).Contains("/repo/npm/pkg");
    }

    [Test]
    [Arguments("https://feed.corp/x#access_token=SECRET", "https://feed.corp/x#access_token=REDACTED")]
    [Arguments("https://feed.corp/x#state=ok&id_token=SECRET",
        "https://feed.corp/x#state=ok&id_token=REDACTED")]
    [Arguments("https://feed.corp/x?take=1#token=SECRET", "https://feed.corp/x?take=1#token=REDACTED")]
    public async Task ToCredentialSafeUrl_CredentialBearingFragment_HasItsValueRedacted(
        string url, string expected)
    {
        await Assert.That(url.ToCredentialSafeUrl()).IsEqualTo(expected)
            .Because("OAuth's implicit flow returns its token in the fragment");
    }

    [Test]
    public async Task ToCredentialSafeUrl_NullUrl_IsReturnedRatherThanThrowing()
    {
        string? url = null;

        await Assert.That(url!.ToCredentialSafeUrl()).IsNull()
            .Because("it runs inside catch blocks, where a throw would lose the original error");
    }

    [Test]
    [Arguments("https://feed.corp/v3/index.json?api-key=s3cr3t", true)]
    [Arguments("https://feed.corp/v3/index.json?token=REDACTED", true, "asking whether redaction would change it would miss an already redacted value")]
    [Arguments("https://feed.corp/openapi.json#access_token=abc", true)]
    [Arguments("https://feed.corp/openapi.json?page=2&private_token=abc", true)]
    [Arguments("https://feed.corp/openapi.json?authority=eu", true, "markers match anywhere in the key, over-broad on purpose")]
    [Arguments("https://feed.corp/x?sig=1", true)]
    [Arguments("https://feed.corp/x?q=token", false, "a marker only in the value is not a secret key")]
    [Arguments("https://feed.corp/v3/index.json", false)]
    [Arguments("https://feed.corp/openapi.json?version=2", false)]
    [Arguments("https://feed.corp/openapi.json#operations", false)]
    [Arguments("https://svc:s3cr3t@feed.corp/v3/index.json", false, "userinfo is a credential, but not a pair")]
    [Arguments("", false)]
    public async Task CarriesPairCredential_AsksWhetherTheParameterIsThere_NotWhatItsValueIs(
        string url, bool expected, string because = "")
    {
        await Assert.That(url.CarriesPairCredential).IsEqualTo(expected).Because(because);
    }
}
