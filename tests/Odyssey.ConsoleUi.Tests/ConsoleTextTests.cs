using Odyssey.ConsoleUi.Theming;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ConsoleTextTests
{
    [Test]
    public async Task DisplayWidth_Ascii_CountsOnePerChar()
    {
        await Assert.That(ConsoleText.DisplayWidth("abc")).IsEqualTo(3);
    }

    [Test]
    public async Task DisplayWidth_Empty_IsZero()
    {
        await Assert.That(ConsoleText.DisplayWidth("")).IsEqualTo(0);
    }

    [Test]
    public async Task DisplayWidth_WideCjk_CountsTwo()
    {
        await Assert.That(ConsoleText.DisplayWidth("你")).IsEqualTo(2).Because("U+4F60 is a full-width CJK ideograph");
    }

    [Test]
    public async Task DisplayWidth_CombiningMark_CountsZero()
    {
        await Assert.That(ConsoleText.DisplayWidth("é")).IsEqualTo(1).Because("\"e\" is 1 column and the combining acute accent U+0301 is 0");
    }

    [Test]
    public async Task DisplayWidth_Emoji_CountsTwo()
    {
        await Assert.That(ConsoleText.DisplayWidth("📦")).IsEqualTo(2);
    }

    [Test]
    public async Task Truncate_ShorterThanMax_ReturnsUnchanged()
    {
        await Assert.That(ConsoleText.Truncate("short", 20)).IsEqualTo("short");
    }

    [Test]
    public async Task Truncate_WideRunesNeverSplitSurrogate_StaysWithinBudget()
    {
        var result = ConsoleText.Truncate("📦📦📦", 3);
        await Assert.That(ConsoleText.DisplayWidth(result)).IsLessThanOrEqualTo(3);
    }

    [Test]
    public async Task Truncate_NonPositiveMax_ReturnsEmpty()
    {
        await Assert.That(ConsoleText.Truncate("anything", 0)).IsEqualTo(string.Empty);
        await Assert.That(ConsoleText.Truncate("anything", -3)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Truncate_LongerThanMax_AppendsEllipsisWithinBudget()
    {
        var result = ConsoleText.Truncate("abcdefghij", 5);
        await Assert.That(result.EndsWith('…')).IsTrue();
        await Assert.That(ConsoleText.DisplayWidth(result)).IsLessThanOrEqualTo(5);
    }
}
