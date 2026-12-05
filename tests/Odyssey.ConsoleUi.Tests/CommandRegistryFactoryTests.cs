using System.CommandLine;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Repl;

namespace Odyssey.ConsoleUi.Tests;

public sealed class CommandRegistryFactoryTests
{
    private static CommandRegistry Registry(bool includeWorkspaceCommands = true) =>
        CommandRegistryFactory.Create(SyntheticCli.BuildRoot(), includeWorkspaceCommands);

    [Test]
    public async Task Create_IncludesEveryLeafCommand_WithMultiWordNamesForNestedVerbs()
    {
        var names = Registry().Names;

        await Assert.That(names).Contains("greet");
        await Assert.That(names).Contains("echo");
        await Assert.That(names).Contains("scan");
        await Assert.That(names).Contains("report show");
        await Assert.That(names).Contains("report list");
    }

    [Test]
    public async Task Create_DerivesDeclaredOptionsAsFlags()
    {
        Registry().TryGet("echo", out var echo);

        await Assert.That(echo.Flags.Select(f => f.Flag)).Contains("--path");
    }

    [Test]
    public async Task Create_ExcludesRecursiveGlobalOptions()
    {
        Registry().TryGet("echo", out var echo);

        await Assert.That(echo.Flags.Select(f => f.Flag)).DoesNotContain("--verbose");
    }

    [Test]
    public async Task Create_KeepsOptionAliases()
    {
        Registry().TryGet("echo", out var echo);

        await Assert.That(echo.Flags.Single(f => f.Flag == "--path").Aliases).IsEquivalentTo(new[] { "-p" });
    }

    [Test]
    public async Task Create_CarriesRecursiveOptionsInheritedFromAncestors_AsGlobalFlags()
    {
        Registry().TryGet("report show", out var show);
        var globals = show.GlobalFlags.Select(f => f.Flag).ToArray();

        await Assert.That(globals).Contains("--verbose");
        await Assert.That(globals).Contains("--help");
    }

    [Test]
    public async Task Create_RecursiveOptionsOnEveryAncestor_AllReachTheLeaf()
    {
        var leaf = new Command("leaf") { new Option<bool>("--depth") { Recursive = true } };
        var inner = new Command("inner") { new Option<bool>("--trace") { Recursive = true }, leaf };
        var root = new RootCommand { new Option<bool>("--verbose") { Recursive = true }, inner };

        CommandRegistryFactory.Create(root, includeWorkspaceCommands: false).TryGet("inner leaf", out var command);

        await Assert.That(command.GlobalFlags.Select(f => f.Flag)).Contains("--verbose");
        await Assert.That(command.GlobalFlags.Select(f => f.Flag)).Contains("--trace");
        await Assert.That(command.GlobalFlags.Select(f => f.Flag)).Contains("--depth");
    }

    [Test]
    public async Task Create_RecursiveOptionRedeclaredBelow_IsKeptOnceWithTheNearestDefinition()
    {
        var leaf = new Command("leaf");
        var inner = new Command("inner") { new Option<bool>("--verbose") { Recursive = true, Description = "inner" }, leaf };
        var root = new RootCommand { new Option<bool>("--verbose") { Recursive = true, Description = "root" }, inner };

        CommandRegistryFactory.Create(root, includeWorkspaceCommands: false).TryGet("inner leaf", out var command);

        await Assert.That(command.GlobalFlags.Single(f => f.Flag == "--verbose").Hint).IsEqualTo("inner");
    }

    [Test]
    public async Task Create_OwnOptionNamedLikeAnInheritedGlobal_StaysAnOwnFlag()
    {
        var leaf = new Command("leaf") { new Option<string>("--verbose") };
        var root = new RootCommand { new Option<bool>("--verbose") { Recursive = true }, leaf };

        CommandRegistryFactory.Create(root, includeWorkspaceCommands: false).TryGet("leaf", out var command);

        await Assert.That(command.Flags.Select(f => f.Flag)).Contains("--verbose");
    }

    [Test]
    public async Task Create_RegistersCommandAliasesResolvingToTheCanonicalCommand()
    {
        var registry = Registry();

        await Assert.That(registry.TryGet("check", out _)).IsTrue();
        await Assert.That(registry.TryGet("repeat", out _)).IsTrue();

        registry.TryGet("check", out var scan);
        await Assert.That(scan.Name).IsEqualTo("scan");
    }

    [Test]
    public async Task Create_ListsClearOnce_WithClsAsAnAliasNotASeparateRow()
    {
        var commands = Registry().Commands;

        var clear = commands.Single(c => c.Name == "clear");
        await Assert.That(clear.Aliases).Contains("cls");
        await Assert.That(commands.Any(c => c.Name == "cls")).IsFalse();
    }

    [Test]
    public async Task Create_AppendsUniversalAndCommonSessionVerbs()
    {
        var names = Registry().Names;

        foreach (var meta in new[] { "help", "exit", "quit", "history", "clear", "cls", "?" })
        {
            await Assert.That(names).Contains(meta);
        }
    }

    [Test]
    public async Task Create_IncludesCd_OnlyWhenWorkspaceCommandsRequested()
    {
        await Assert.That(Registry(includeWorkspaceCommands: true).TryGet("cd", out _)).IsTrue();
        await Assert.That(Registry(includeWorkspaceCommands: false).TryGet("cd", out _)).IsFalse();
    }

    [Test]
    public async Task Create_OrdersRealCommandsBeforeMetaCommands()
    {
        var names = Registry().Names.ToList();

        await Assert.That(names.IndexOf("greet")).IsLessThan(names.IndexOf("help"));
        await Assert.That(names.IndexOf("report show")).IsLessThan(names.IndexOf("help"));
    }
}
