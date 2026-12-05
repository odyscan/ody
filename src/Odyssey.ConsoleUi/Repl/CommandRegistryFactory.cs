using System.CommandLine;
using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Builds a <see cref="CommandRegistry"/> from a System.CommandLine tree. Leaf commands become commands
/// (nested ones get names like <c>report show</c>), their options become flags and recursive options
/// become global flags. The REPL's own verbs are added too.
/// </summary>
public static class CommandRegistryFactory
{
    /// <summary>Builds the registry for <paramref name="root"/> plus the REPL verbs.</summary>
    /// <param name="root">The command tree.</param>
    /// <param name="includeWorkspaceCommands">
    /// Adds <c>cd</c>. Pass <c>true</c> when the session tracks a workspace directory, so the registry
    /// never offers a verb the loop rejects.
    /// </param>
    public static CommandRegistry Create(RootCommand root, bool includeWorkspaceCommands)
    {
        ArgumentNullException.ThrowIfNull(root);

        var registry = new CommandRegistry();

        foreach (var (name, command, globalFlags) in Leaves(root, string.Empty, RecursiveFlagsOf(root)))
        {
            registry.Add(new CommandDefinition
            {
                Name = name,
                Description = command.Description ?? string.Empty,
                Aliases = [.. command.Aliases.Select(alias => WithLastWordReplaced(name, alias))],
                Flags = OwnFlagsOf(command),
                GlobalFlags = globalFlags,
            });
        }

        foreach (var replVerb in ReplBuiltinCommands.All.Concat(ReplSessionCommands.Common))
        {
            registry.Add(replVerb);
        }

        if (includeWorkspaceCommands)
        {
            registry.Add(ReplSessionCommands.ChangeDirectory);
        }

        return registry;
    }

    /// <summary>
    /// Yields each leaf command with its full name and the recursive options it gets from itself and its
    /// parents.
    /// </summary>
    private static IEnumerable<(string Name, Command Command, FlagDefinition[] GlobalFlags)> Leaves(
        Command command, string prefix, FlagDefinition[] inherited)
    {
        foreach (var sub in command.Subcommands)
        {
            var name = prefix.Length == 0 ? sub.Name : $"{prefix} {sub.Name}";
            FlagDefinition[] globalFlags =
                [.. RecursiveFlagsOf(sub).Concat(inherited).DistinctBy(flag => flag.Flag, StringComparer.OrdinalIgnoreCase)];
            if (sub.Subcommands.Count == 0)
            {
                yield return (name, sub, globalFlags);
            }
            else
            {
                foreach (var leaf in Leaves(sub, name, globalFlags))
                {
                    yield return leaf;
                }
            }
        }
    }

    private static FlagDefinition[] OwnFlagsOf(Command command) =>
        [.. command.Options.Where(option => !option.Recursive).Select(ToFlag)];

    private static FlagDefinition[] RecursiveFlagsOf(Command command) =>
        [.. command.Options.Where(option => option.Recursive).Select(ToFlag)];

    private static FlagDefinition ToFlag(Option option) =>
        new(option.Name, option.Description ?? string.Empty) { Aliases = [.. option.Aliases] };

    private static string WithLastWordReplaced(string name, string alias)
    {
        var lastSpace = name.LastIndexOf(' ');
        return lastSpace < 0 ? alias : $"{name[..lastSpace]} {alias}";
    }
}
