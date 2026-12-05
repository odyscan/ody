namespace Odyssey.NuGet.Tests;

public sealed class NuGetEcosystemTests
{
    [Test]
    [Arguments("4.0", "4.0.0")]
    [Arguments("1.0.0.0", "1.0.0")]
    [Arguments("4.8.0.1", "4.8.0.1")]
    [Arguments(" 2.1 ", "2.1.0")]
    [Arguments("1.0.0-Beta", "1.0.0-Beta")]
    public async Task CanonicalVersion_ParseableVersion_IsTheRegistrysSpelling(string input, string expected)
    {
        await Assert.That(NuGetEcosystem.CanonicalVersion(input)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("latest")]
    [Arguments("")]
    [Arguments("[1.0,2.0)")]
    public async Task CanonicalVersion_NotAVersion_IsKeptAsWritten(string input)
    {
        await Assert.That(NuGetEcosystem.CanonicalVersion(input)).IsEqualTo(input);
    }
}
