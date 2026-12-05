namespace Odyssey.Abstractions.Tests;

public sealed class BoundedTextExtensionsTests
{
    [Test]
    public async Task Truncated_ValueWithinTheBound_IsUntouched()
    {
        await Assert.That("short".Truncated(10)).IsEqualTo("short");
        await Assert.That("exactly-10".Truncated(10)).IsEqualTo("exactly-10");
    }

    [Test]
    public async Task Truncated_AstralCharacterOnTheBound_BacksOffRatherThanSplittingIt()
    {
        var truncated = "ab😀cd".Truncated(3);

        await Assert.That(truncated).IsEqualTo("ab")
            .Because("the emoji's surrogate pair is units 2 and 3, so a bound of 3 lands inside it");
        await Assert.That(truncated.Any(char.IsSurrogate)).IsFalse();
    }

    [Test]
    public async Task Truncated_AstralCharacterInsideTheBound_IsKeptWhole()
    {
        var truncated = "ab😀cd".Truncated(4);

        await Assert.That(truncated).IsEqualTo("ab😀")
            .Because("a back-off that always dropped the last unit would cut the emoji here");
    }
}
