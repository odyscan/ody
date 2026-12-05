using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialResolutionTests
{
    [Test]
    public async Task Refused_WithoutADenial_Throws()
    {
        await Assert.That(() => CredentialResolution.Refused(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Refused_CarriesTheDenialSoTheWalkCanStop()
    {
        var denial = new CredentialDenial("evil.example", "/repo/.npmrc", CredentialTrustDenial.UntrustedHost);

        var resolution = CredentialResolution.Refused(denial);

        await Assert.That(resolution.Denial).IsEqualTo(denial);
        await Assert.That(resolution.Credential.IsAnonymous).IsTrue();
    }

    [Test]
    public async Task NotDeclared_HasNoDenial()
    {
        await Assert.That(CredentialResolution.NotDeclared.Denial).IsNull();
    }
}
