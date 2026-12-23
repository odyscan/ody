using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Repl;

namespace Odyssey.ConsoleUi.Tests;

public sealed class CompletionSuggesterTests
{
    private static CompletionSuggester Suggester() =>
        new(CommandRegistryFactory.Create(SyntheticCli.BuildRoot(), includeWorkspaceCommands: true));

    [Test]
    public async Task Suggest_CommandPrefix_ReturnsMatchingCommands()
    {
        await Assert.That(Suggester().Suggest("gre")).IsEquivalentTo(new[] { "greet" });
    }

    [Test]
    public async Task Suggest_Empty_ReturnsNothing()
    {
        await Assert.That(Suggester().Suggest("")).IsEmpty();
    }

    [Test]
    public async Task Suggest_KnownCommandWithTrailingSpace_ReturnsItsOwnLongFlags()
    {
        await Assert.That(Suggester().Suggest("echo "))
            .IsEquivalentTo(new[] { "echo --path", "echo --times" });
    }

    [Test]
    [Arguments("echo ", "echo npm:express|echo npm:zod|echo --path|echo --times")]
    [Arguments("echo NPM:z", "echo npm:zod")]
    [Arguments("echo npm:zod ", "echo --path|echo --times")]
    [Arguments("echo --path ", "echo --times")]
    [Arguments("echo --path . np", "")]
    [Arguments("echo --", "echo --path|echo --times")]
    [Arguments("greet ", "")]
    public async Task Suggest_CommandWhoseArgumentHasKnownValues_OffersThemFirstAndOnlyAsItsFirstWord(string typed, string expected)
    {
        var registry = CommandRegistryFactory.Create(SyntheticCli.BuildRoot(), includeWorkspaceCommands: true);
        registry.ArgumentValues = command => command == "echo" ? ["npm:express", "npm:zod"] : [];

        await Assert.That(string.Join('|', new CompletionSuggester(registry).Suggest(typed))).IsEqualTo(expected)
            .Because("the argument takes one value, and a word after a flag may be that flag's own value");
    }

    [Test]
    public async Task Suggest_UsedFlag_IsExcluded()
    {
        await Assert.That(Suggester().Suggest("echo --path . "))
            .IsEquivalentTo(new[] { "echo --times" });
    }

    [Test]
    public async Task Suggest_FlagUsedByAlias_IsExcluded()
    {
        await Assert.That(Suggester().Suggest("echo -p . "))
            .IsEquivalentTo(new[] { "echo --times" });
    }

    [Test]
    [Arguments("echo --path=. ")]
    [Arguments("echo -p:. ")]
    public async Task Suggest_FlagUsedWithAttachedValue_IsExcluded(string input)
    {
        await Assert.That(Suggester().Suggest(input)).IsEquivalentTo(new[] { "echo --times" });
    }

    [Test]
    public async Task Suggest_UnknownCommandWithSpace_ReturnsNothing()
    {
        await Assert.That(Suggester().Suggest("bogus ")).IsEmpty();
    }

    [Test]
    public async Task Suggest_FirstWordPrefixOfMultiWord_OffersFullNames()
    {
        await Assert.That(Suggester().Suggest("repo"))
            .IsEquivalentTo(new[] { "report list", "report show" });
    }

    [Test]
    public async Task Suggest_CommandStemWithTrailingSpace_OffersSubcommands()
    {
        await Assert.That(Suggester().Suggest("report "))
            .IsEquivalentTo(new[] { "report list", "report show" });
    }

    [Test]
    public async Task Suggest_SecondWordPrefix_CompletesMultiWordCommandName()
    {
        await Assert.That(Suggester().Suggest("report sh"))
            .IsEquivalentTo(new[] { "report show" });
    }

    [Test]
    public async Task Suggest_MultiWordCommandWithTrailingSpace_ReturnsFlags()
    {
        await Assert.That(Suggester().Suggest("report show "))
            .IsEquivalentTo(new[] { "report show --format" });
    }

    [Test]
    public async Task Suggest_MultiWordCommandFlagPrefix_ReturnsMatchingFlags()
    {
        await Assert.That(Suggester().Suggest("report show --fo"))
            .IsEquivalentTo(new[] { "report show --format" });
    }

    [Test]
    public async Task Suggest_MultiWordCommandWithNoFlags_ReturnsNothing()
    {
        await Assert.That(Suggester().Suggest("report list ")).IsEmpty();
    }
}
