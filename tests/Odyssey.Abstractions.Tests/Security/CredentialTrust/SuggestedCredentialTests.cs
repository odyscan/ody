using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class SuggestedCredentialTests
{
    [Test]
    public async Task From_AnAnonymousCredential_OffersNothing()
    {
        var suggestion = SuggestedCredential.From(
            AuthCredential.None, "/home/dev/.npmrc", "${NPM_TOKEN}", EnvironmentReferenceSyntax.Brace);

        await Assert.That(suggestion).IsNull();
    }
}
