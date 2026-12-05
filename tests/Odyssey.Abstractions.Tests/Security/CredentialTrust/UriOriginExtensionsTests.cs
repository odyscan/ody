using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class UriOriginExtensionsTests
{
    [Test]
    [Arguments("https://api.nuget.org/v3/index.json", "https://api.nuget.org/v3/registrations2/pkg.json", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://API.NUGET.ORG/other", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "HTTPS://api.nuget.org/other", true)]
    [Arguments("https://api.nuget.org:443/v3/index.json", "https://api.nuget.org/other", true)]
    [Arguments("http://api.nuget.org:80/v3/index.json", "http://api.nuget.org/other", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://evil.example/catalog.json", false)]
    [Arguments("https://api.nuget.org/v3/index.json", "http://api.nuget.org/v3/index.json", false)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://api.nuget.org:8443/v3/index.json", false)]
    public async Task IsSameOriginAs_ComparesSchemeHostAndPort(string a, string b, bool expected)
    {
        var result = new Uri(a).IsSameOriginAs(new Uri(b));

        await Assert.That(result).IsEqualTo(expected);
    }

    [Test]
    public async Task IsSameOriginAs_RelativeUriOnEitherSide_IsFalse()
    {
        var absolute = new Uri("https://api.nuget.org/v3/index.json");
        var relative = new Uri("/v3/index.json", UriKind.Relative);

        await Assert.That(absolute.IsSameOriginAs(relative)).IsFalse();
        await Assert.That(relative.IsSameOriginAs(absolute)).IsFalse();
    }

    [Test]
    public async Task IsSameOriginAs_NullArgument_Throws()
    {
        var uri = new Uri("https://api.nuget.org/v3/index.json");

        await Assert.That(() => uri.IsSameOriginAs(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ToCredentialSafeOrigin_KeepsSchemeHostAndPort_AndDropsTheUserinfo()
    {
        await Assert.That(new Uri("https://u:p@nexus.corp:8443/x").ToCredentialSafeOrigin())
            .IsEqualTo("https://nexus.corp:8443");
    }

    [Test]
    public async Task ToCredentialSafeOrigin_ForARelativeUri_IsEmpty()
    {
        await Assert.That(new Uri("/x", UriKind.Relative).ToCredentialSafeOrigin()).IsEmpty();
    }

    [Test]
    [Arguments("https://api.nuget.org/v3/index.json", "https://evil.example/feed.json", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://api.nuget.org/v3/flatcontainer/pkg", false)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://api.nuget.org:443/v3/index.json", false)]
    [Arguments("https://api.nuget.org/v3/index.json", "https://api.nuget.org:8443/v3/index.json", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "http://api.nuget.org/v3/index.json", true)]
    [Arguments("https://api.nuget.org/feed?k=v", "https://api.nuget.org/feed?k=w", false)]
    [Arguments("https://svc:s3cr3t@nexus.corp/a", "https://nexus.corp/b", false)]
    [Arguments("https://api.nuget.org/v3/index.json", "file:///etc/passwd", true)]
    [Arguments("https://api.nuget.org/v3/index.json", "/relative", true)]
    public async Task OriginChangedTo_DetectsOriginChange_NotPathOrQueryOnly(string oldUrl, string newUrl, bool expected)
    {
        await Assert.That(oldUrl.OriginChangedTo(newUrl)).IsEqualTo(expected);
    }
}
