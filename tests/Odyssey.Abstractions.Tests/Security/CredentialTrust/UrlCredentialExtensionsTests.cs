using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

/// <summary>A URL may carry a credential as userinfo, but it is split off before the URL is stored.</summary>
public sealed class UrlCredentialExtensionsTests
{
    [Test]
    [Arguments("https://user:pass@nexus.corp/repo", "https://nexus.corp/repo", "user", "pass")]
    [Arguments("https://:pass@nexus.corp/repo", "https://nexus.corp/repo", "", "pass", "this is the PAT form, whose username feeds ignore")]
    [Arguments("https://user:@nexus.corp/repo", "https://nexus.corp/repo", "user", "", "it splits with an empty secret, so a caller can refuse it")]
    [Arguments("https://user:p@ss@nexus.corp/repo", "https://nexus.corp/repo", "user", "p@ss", "the last '@' wins, since a password may contain one")]
    [Arguments("https://user:p/ss@nexus.corp/repo", "https://nexus.corp/repo", "user", "p/ss", "Uri cannot parse a '/' in the password")]
    [Arguments("https://user:p%40ss@nexus.corp/repo", "https://nexus.corp/repo", "user", "p@ss")]
    [Arguments("https://user:tok@nexus.corp/@scope/pkg", "https://nexus.corp/@scope/pkg", "user", "tok", "it cuts at the host, not at the scope's '@'")]
    [Arguments("https://user:pass@nexus.corp:8443/repo", "https://nexus.corp:8443/repo", "user", "pass")]
    [Arguments("user:token@nexus.corp/repo", "nexus.corp/repo", "user", "token")]
    public async Task TrySplitCredential_RemovesUserInfo_AndReportsBothHalves(
        string url, string expectedRouting, string expectedUsername, string expectedSecret, string because = "")
    {
        var split = url.TrySplitCredential(out var routingUrl, out var username, out var secret);

        await Assert.That(split).IsTrue();
        await Assert.That((routingUrl, username, secret))
            .IsEqualTo((expectedRouting, expectedUsername, expectedSecret)).Because(because);
    }

    [Test]
    [Arguments("https://api.nuget.org/v3/index.json")]
    [Arguments("https://nexus.corp:8443/repo/nuget/index.json")]
    [Arguments("https://registry.npmjs.org/@scope/pkg", "an '@' in the path is ordinary, as in every npm scoped package")]
    [Arguments("https://user@nexus.corp/repo", "userinfo with no colon carries no secret")]
    [Arguments("https://[::1]/@scope/pkg", "an IPv6 literal is all colons; the '@' after it belongs to the path")]
    [Arguments("https://[2001:db8::1]:8443/@scope/pkg")]
    [Arguments("https://")]
    [Arguments("https://nexus.corp:abc/repo", "a non-numeric port with no '@' anywhere is no cut-off password")]
    [Arguments("")]
    public async Task TrySplitCredential_WithNoSecretToExtract_LeavesTheUrlAlone(string url, string because = "")
    {
        var split = url.TrySplitCredential(out var routingUrl, out var username, out var secret);

        await Assert.That((split, routingUrl, username, secret)).IsEqualTo((false, url, "", "")).Because(because);
    }

    [Test]
    [Arguments("https://u:p@nexus.corp/x", "https://nexus.corp/x")]
    [Arguments("https://nexus.corp/x", "https://nexus.corp/x")]
    public async Task RoutingUrl_IsTheUrlWithoutItsCredential(string url, string expected)
    {
        await Assert.That(url.RoutingUrl).IsEqualTo(expected);
    }

    [Test]
    [Arguments("https://user:pass@nexus.corp/repo")]
    [Arguments("https://user:p@ss@nexus.corp/repo")]
    [Arguments("https://user:p/ss@nexus.corp/repo")]
    [Arguments("https://user:tok@nexus.corp/@scope/pkg")]
    [Arguments("https://user:tok@[::1]:8443/repo")]
    public async Task TrySplitCredential_LeavesNothingForTheRedactorToStrip(string url)
    {
        url.TrySplitCredential(out var routingUrl, out _, out _);

        await Assert.That(routingUrl.ToCredentialSafeUrl()).IsEqualTo(routingUrl)
            .Because("splitting and redaction must agree on where the userinfo ends");
    }
}
