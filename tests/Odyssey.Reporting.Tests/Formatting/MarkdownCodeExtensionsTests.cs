using Odyssey.Reporting.Formatting;

namespace Odyssey.Reporting.Tests.Formatting;

public sealed class MarkdownCodeExtensionsTests
{
    private const char Escape = (char)0x1B;
    private const char Delete = (char)0x7F;
    private const char ControlSequenceIntroducer = (char)0x9B;
    private const char RightToLeftOverride = (char)0x202E;

    [Test]
    [Arguments("```", 4)]
    [Arguments("a ``` b", 4)]
    [Arguments("`````", 6)]
    [Arguments("`", 3)]
    [Arguments("no backticks here", 3)]
    public async Task ToFencedMarkdownBlock_OutrunsTheLongestBacktickRunInThePayload(string payload, int expectedFenceLength)
    {
        var block = payload.ToFencedMarkdownBlock();
        var fence = new string('`', expectedFenceLength);

        await Assert.That(block).StartsWith(fence + "text");
        await Assert.That(block).EndsWith(fence);
        await Assert.That(block).DoesNotContain(fence + "`");
    }

    [Test]
    public async Task ToFencedMarkdownBlock_PreservesThePayloadVerbatim()
    {
        const string payload = "<img src=x onerror=alert(1)>\n[link](https://evil.example)";

        await Assert.That(payload.ToFencedMarkdownBlock()).Contains(payload);
    }

    [Test]
    public async Task ToFencedMarkdownBlock_StripsTerminalControlSequences()
    {
        var payload = $"clear{Escape}[2J{Escape}]0;pwned\a and {ControlSequenceIntroducer}31m red {Delete}";

        var block = payload.ToFencedMarkdownBlock();

        await Assert.That(block).DoesNotContain(Escape.ToString());
        await Assert.That(block).DoesNotContain(ControlSequenceIntroducer.ToString());
        await Assert.That(block).DoesNotContain(Delete.ToString());
        await Assert.That(block).DoesNotContain("\a");
        await Assert.That(block).Contains("clear[2J]0;pwned and 31m red ");
    }

    [Test]
    public async Task ToFencedMarkdownBlock_StripsBidiOverridesButKeepsLineStructure()
    {
        var payload = $"first{RightToLeftOverride}\n\tsecond";

        var block = payload.ToFencedMarkdownBlock();

        await Assert.That(block).DoesNotContain(RightToLeftOverride.ToString());
        await Assert.That(block).Contains("first\n\tsecond");
    }

    [Test]
    [Arguments("safe\rfake", "safefake")]
    [Arguments("one\r\ntwo\r", "one\r\ntwo")]
    [Arguments("one\r\r\ntwo", "one\r\ntwo")]
    public async Task ToFencedMarkdownBlock_ACarriageReturn_StaysOnlyInALineBreak(string payload, string expected)
    {
        await Assert.That(payload.ToFencedMarkdownBlock()).IsEqualTo(
            $"```text{Environment.NewLine}{expected}{Environment.NewLine}```");
    }

    [Test]
    public async Task ToFencedMarkdownBlock_PutsTheFencesOnTheirOwnLines()
    {
        var block = "payload".ToFencedMarkdownBlock();

        await Assert.That(block).IsEqualTo(
            $"```text{Environment.NewLine}payload{Environment.NewLine}```");
    }

    [Test]
    public async Task ToFencedMarkdownBlock_OnEmptyPayload_StillProducesABalancedFence()
    {
        await Assert.That(string.Empty.ToFencedMarkdownBlock()).IsEqualTo(
            $"```text{Environment.NewLine}{Environment.NewLine}```");
    }

    [Test]
    [Arguments("https://osv.dev/vulnerability/GHSA-abcd-1234", "`https://osv.dev/vulnerability/GHSA-abcd-1234`")]
    [Arguments("a`b", "``a`b``")]
    [Arguments("a``b`c", "```a``b`c```")]
    [Arguments("`a", "`` `a ``")]
    [Arguments("a`", "`` a` ``")]
    [Arguments("`a`", "`` `a` ``")]
    [Arguments("``", "``` `` ```")]
    public async Task ToMarkdownCodeSpan_OutrunsTheLongestBacktickRunInTheValue(string input, string expected)
    {
        await Assert.That(input.ToMarkdownCodeSpan()).IsEqualTo(expected);
    }

    [Test]
    public async Task ToMarkdownCodeSpan_KeepsTheValueOnOneLine()
    {
        await Assert.That("one\r\n## two".ToMarkdownCodeSpan()).IsEqualTo("`one ## two`");
    }
}
