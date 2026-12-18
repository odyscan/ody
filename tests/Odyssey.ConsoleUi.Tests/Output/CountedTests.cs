using Odyssey.ConsoleUi.Output;

namespace Odyssey.ConsoleUi.Tests.Output;

public sealed class CountedTests
{
    [Test]
    [Arguments(1, "1 warning")]
    [Arguments(3, "3 warnings")]
    [Arguments(0, "0 warnings")]
    public async Task Of_Count_PicksTheNounsForm(int count, string expected)
    {
        await Assert.That(Counted.Of(count, "warning")).IsEqualTo(expected);
    }

    [Test]
    public async Task IfAny_Zero_IsNull()
    {
        await Assert.That(Counted.IfAny(0, "warning")).IsNull();
    }
}
