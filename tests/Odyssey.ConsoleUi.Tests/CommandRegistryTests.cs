using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Tests;

public sealed class CommandRegistryTests
{
    [Test]
    public async Task TryGet_IsCaseInsensitive()
    {
        var registry = Sample.Registry();
        await Assert.That(registry.TryGet("DISCOVER", out _)).IsTrue();
    }

    [Test]
    public async Task TryGet_UnknownCommand_IsFalse()
    {
        await Assert.That(Sample.Registry().TryGet("nope", out _)).IsFalse();
    }

    [Test]
    public async Task TryGet_KnownCommand_ReturnsDefinitionWithFlags()
    {
        Sample.Registry().TryGet("discover", out var command);
        await Assert.That(command.Description).IsEqualTo("Build a catalog");
        await Assert.That(command.Flags.Select(f => f.Flag)).IsEquivalentTo(new[] { "--path", "--types" });
    }

    [Test]
    public async Task Names_PreserveInsertionOrder()
    {
        await Assert.That(Sample.Registry().Names)
            .IsEquivalentTo(new[] { "status", "login", "discover", "scan" });
    }

    [Test]
    public async Task Add_SameName_ReplacesWithoutDuplicating()
    {
        var registry = new CommandRegistry()
            .Add(new CommandDefinition { Name = "scan", Description = "old" })
            .Add(new CommandDefinition { Name = "scan", Description = "new" });

        registry.TryGet("scan", out var command);
        await Assert.That(registry.Names.Count).IsEqualTo(1);
        await Assert.That(command.Description).IsEqualTo("new");
    }

    [Test]
    public async Task Add_WithAliases_ResolvesAliasToTheSameDefinition()
    {
        var registry = new CommandRegistry()
            .Add(new CommandDefinition { Name = "clear", Aliases = ["cls"], Description = "Clear the screen" });

        await Assert.That(registry.TryGet("cls", out _)).IsTrue();
        registry.TryGet("cls", out var command);
        await Assert.That(command.Name).IsEqualTo("clear");
    }

    [Test]
    public async Task Names_IncludeAliasesRightAfterTheirCommand()
    {
        var registry = new CommandRegistry()
            .Add(new CommandDefinition { Name = "clear", Aliases = ["cls"], Description = "Clear the screen" });

        await Assert.That(registry.Names).IsEquivalentTo(new[] { "clear", "cls" });
    }

    [Test]
    public async Task Commands_ListEachCommandOnce_EvenWithAliases()
    {
        var registry = new CommandRegistry()
            .Add(new CommandDefinition { Name = "clear", Aliases = ["cls"], Description = "Clear the screen" });

        await Assert.That(registry.Commands.Count).IsEqualTo(1);
        await Assert.That(registry.Commands[0].Name).IsEqualTo("clear");
    }

    [Test]
    public async Task Add_ReplacingCommand_DropsItsOldAliases()
    {
        var registry = new CommandRegistry()
            .Add(new CommandDefinition { Name = "clear", Aliases = ["cls"], Description = "old" })
            .Add(new CommandDefinition { Name = "clear", Description = "new" });

        await Assert.That(registry.TryGet("cls", out _)).IsFalse();
        await Assert.That(registry.Names).IsEquivalentTo(new[] { "clear" });
    }
}
