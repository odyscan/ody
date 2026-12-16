using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.OpenCli.Tests.Repl;

/// <summary>Checks the registry <see cref="CommandRegistryFactory"/> derives from the real command tree.</summary>
public sealed class CommandRegistryFactoryTests
{
    private static ConsoleUi.Commands.CommandRegistry Registry() =>
        CommandRegistryFactory.Create(CliBootstrapper.BuildRootCommand(TestLogFolder.Path), includeWorkspaceCommands: true);

    [Test]
    public async Task Create_IncludesEveryLeafCommand_WithMultiWordNamesForNestedVerbs()
    {
        var names = Registry().Names;

        await Assert.That(names).Contains("discover");
        await Assert.That(names).Contains("scan");
        await Assert.That(names).Contains("report list");
        await Assert.That(names).Contains("report show");
        await Assert.That(names).Contains("search npm");
        await Assert.That(names).Contains("search nuget");
        await Assert.That(names).Contains("details npm");
        await Assert.That(names).Contains("details nuget");
    }

    [Test]
    public async Task Create_DerivesDeclaredOptionsAsFlags()
    {
        Registry().TryGet("discover", out var discover);
        await Assert.That(discover.Flags.Select(f => f.Flag)).Contains("--path");

        Registry().TryGet("search npm", out var searchNpm);
        await Assert.That(searchNpm.Flags.Select(f => f.Flag)).Contains("--take");
        await Assert.That(searchNpm.Flags.Select(f => f.Flag)).Contains("--registry");
    }

    [Test]
    public async Task Create_ExcludesGlobalAndHelpFlags()
    {
        Registry().TryGet("discover", out var discover);
        var flags = discover.Flags.Select(f => f.Flag).ToArray();

        await Assert.That(flags).DoesNotContain("--json");
        await Assert.That(flags).DoesNotContain("--help");
    }

    [Test]
    [Arguments("report show", "--json")]
    [Arguments("search npm", "-r")]
    [Arguments("scan", "-p")]
    [Arguments("discover", "--verbose")]
    public async Task Read_LiveTree_KnowsMultiWordCommandsAliasesAndGlobalFlags(string command, string flag)
    {
        var words = TypedLine.Read($"{command} {flag}", Registry()).Words;

        var expected = string.Join(' ', command.Split(' ').Select(_ => "Command").Append("Flag"));
        await Assert.That(string.Join(' ', words.Select(w => w.Kind))).IsEqualTo(expected);
    }

    [Test]
    public async Task Create_RegistersCommandAliasesAsTheirOwnCommands()
    {
        await Assert.That(Registry().TryGet("check", out _)).IsTrue().Because("check is an alias of scan");
    }

    [Test]
    public async Task Create_AppendsBuiltinAndSessionMetaCommands()
    {
        var names = Registry().Names;

        foreach (var meta in new[] { "help", "exit", "quit", "cd", "history", "clear", "?" })
        {
            await Assert.That(names).Contains(meta);
        }
    }

    [Test]
    public async Task Create_OrdersRealCommandsBeforeMetaCommands()
    {
        var names = Registry().Names.ToList();

        await Assert.That(names.IndexOf("discover")).IsLessThan(names.IndexOf("help"));
        await Assert.That(names.IndexOf("details nuget")).IsLessThan(names.IndexOf("help"));
    }
}
