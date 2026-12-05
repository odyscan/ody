namespace Odyssey.Abstractions.Tests;

public sealed class RegistryStandingExtensionsTests
{
    [Test]
    [Arguments(RegistryStanding.Offered, "offered")]
    [Arguments(RegistryStanding.Delisted, "delisted")]
    [Arguments(RegistryStanding.Removed, "removed")]
    public async Task WordAndFromWord_MapEachStandingToItsStoredWordAndBack(RegistryStanding standing, string word)
    {
        await Assert.That(standing.Word).IsEqualTo(word);
        await Assert.That(RegistryStanding.FromWord(word)).IsEqualTo(standing);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("Removed")]
    [Arguments("withdrawn")]
    public async Task FromWord_AnythingButAStoredWord_IsNull(string? word)
    {
        await Assert.That(RegistryStanding.FromWord(word)).IsNull();
    }
}
