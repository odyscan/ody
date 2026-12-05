using Odyssey.ConsoleUi.Parsing;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ArgTokenizerTests
{
    [Test]
    public async Task Split_SimpleLine_SplitsOnWhitespace()
    {
        var tokens = ArgTokenizer.Split("discover --path src");
        await Assert.That(tokens).IsEquivalentTo(new[] { "discover", "--path", "src" });
    }

    [Test]
    public async Task Split_DoubleQuotedSpan_KeepsInternalSpaces()
    {
        var tokens = ArgTokenizer.Split("scan --path \"my dir/sub\"");
        await Assert.That(tokens).IsEquivalentTo(new[] { "scan", "--path", "my dir/sub" });
    }

    [Test]
    public async Task Split_SingleQuotedSpan_KeepsInternalSpaces()
    {
        var tokens = ArgTokenizer.Split("a 'b c' d");
        await Assert.That(tokens).IsEquivalentTo(new[] { "a", "b c", "d" });
    }

    [Test]
    public async Task Split_EmptyQuotes_ContributeNoToken()
    {
        var tokens = ArgTokenizer.Split("a \"\" b");
        await Assert.That(tokens).IsEquivalentTo(new[] { "a", "b" });
    }

    [Test]
    public async Task Split_WhitespaceOnly_ReturnsEmpty()
    {
        await Assert.That(ArgTokenizer.Split("   ")).IsEmpty();
    }
}
