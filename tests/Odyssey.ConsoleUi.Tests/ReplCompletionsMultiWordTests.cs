using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplCompletionsMultiWordTests
{
    private static CompletionSuggester Suggester() => new(Sample.NestedRegistry());

    [Test]
    public async Task Items_FirstWordPrefix_ExpandsToFullMultiWordNames()
    {
        var items = ReplCompletions.Items("rep", 3, Sample.NestedRegistry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText))
            .IsEquivalentTo(new[] { "report list", "report show" });
    }

    [Test]
    public async Task Items_SecondWordPrefix_ReplacesOnlyThatWord()
    {
        var items = ReplCompletions.Items("report sh", 9, Sample.NestedRegistry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText)).IsEquivalentTo(new[] { "show" });
    }

    [Test]
    public async Task SpanToReplace_SecondWordPrefix_CoversThatWord()
    {
        var span = ReplCompletions.SpanToReplace("report sh", 9);

        await Assert.That(span.Start).IsEqualTo(7);
        await Assert.That(span.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Items_MultiWordCommandTrailingSpace_OffersFlagReplacement()
    {
        var items = ReplCompletions.Items("details npm ", 12, Sample.NestedRegistry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText)).IsEquivalentTo(new[] { "--version" });
    }

    [Test]
    public async Task SpanToReplace_MultiWordFlagPrefix_CoversFlagToken()
    {
        var span = ReplCompletions.SpanToReplace("details npm --ver", 17);

        await Assert.That(span.Start).IsEqualTo(12);
        await Assert.That(span.Length).IsEqualTo(5);
    }

    [Test]
    public async Task Complete_MultiWordWithFlag_ResolvesOwningCommand()
    {
        var result = Suggester().Complete("details npm --version");

        await Assert.That(result.Command!.Name).IsEqualTo("details npm");
    }

    [Test]
    public async Task Items_IndentedFirstWordPrefix_ExpandsToFullMultiWordNames()
    {
        var items = ReplCompletions.Items("  rep", 5, Sample.NestedRegistry(), Suggester());

        await Assert.That(items.Select(i => i.ReplacementText))
            .IsEquivalentTo(new[] { "report list", "report show" });
    }

    [Test]
    public async Task SpanToReplace_IndentedFirstWordPrefix_CoversOnlyTheWord()
    {
        var span = ReplCompletions.SpanToReplace("  rep", 5);

        await Assert.That(span.Start).IsEqualTo(2);
        await Assert.That(span.Length).IsEqualTo(3);
    }
}
