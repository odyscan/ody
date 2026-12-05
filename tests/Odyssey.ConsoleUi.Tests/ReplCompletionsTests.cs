using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplCompletionsTests
{
    private static CompletionSuggester Suggester() => new(Sample.Registry());

    [Test]
    public async Task Items_CommandPrefix_ExpandsToFullCommand()
    {
        var items = ReplCompletions.Items("dis", 3, Sample.Registry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText)).IsEquivalentTo(new[] { "discover" });
    }

    [Test]
    public async Task SpanToReplace_CommandPrefix_CoversWholeWord()
    {
        var span = ReplCompletions.SpanToReplace("dis", 3);

        await Assert.That(span.Start).IsEqualTo(0);
        await Assert.That(span.Length).IsEqualTo(3);
    }

    [Test]
    public async Task Items_FlagPrefix_ReplacesOnlyTheFlag()
    {
        var items = ReplCompletions.Items("discover --", 11, Sample.Registry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText))
            .IsEquivalentTo(new[] { "--path", "--types" });
    }

    [Test]
    public async Task SpanToReplace_FlagPrefix_CoversFlagToken()
    {
        var span = ReplCompletions.SpanToReplace("discover --", 11);

        await Assert.That(span.Start).IsEqualTo(9);
        await Assert.That(span.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Items_Empty_ReturnsNothing()
    {
        await Assert.That(ReplCompletions.Items(string.Empty, 0, Sample.Registry(), Suggester())).IsEmpty();
    }
}
