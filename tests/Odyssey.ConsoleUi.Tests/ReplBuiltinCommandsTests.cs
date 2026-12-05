using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplBuiltinCommandsTests
{
    [Test]
    public async Task All_ContainsTheUniversalReplVerbs()
    {
        await Assert.That(ReplBuiltinCommands.All.Select(c => c.Name))
            .IsEquivalentTo(new[] { "help", "exit" });
    }

    [Test]
    public async Task All_ExposesSynonymsAsAliasesNotSeparateCommands()
    {
        var help = ReplBuiltinCommands.All.Single(c => c.Name == "help");
        var exit = ReplBuiltinCommands.All.Single(c => c.Name == "exit");

        await Assert.That(help.Aliases).Contains("?");
        await Assert.That(exit.Aliases).Contains("quit");
    }

    [Test]
    public async Task All_EveryVerbHasADescriptionAndNoFlags()
    {
        foreach (var command in ReplBuiltinCommands.All)
        {
            await Assert.That(command.Description).IsNotEmpty();
            await Assert.That(command.Flags).IsEmpty();
        }
    }

    [Test]
    public async Task All_NamesAndAliasesAreUnique()
    {
        var all = ReplBuiltinCommands.All
            .SelectMany(c => new[] { c.Name }.Concat(c.Aliases))
            .ToArray();
        await Assert.That(all.Distinct().Count()).IsEqualTo(all.Length);
    }
}
