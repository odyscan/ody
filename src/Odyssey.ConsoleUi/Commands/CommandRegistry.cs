namespace Odyssey.ConsoleUi.Commands;

/// <summary>
/// The commands a REPL offers, in the order the host added them, looked up case-insensitively. Drives
/// completion, highlighting and help. Aliases resolve to their command, but <see cref="Commands"/> holds
/// each command once.
/// </summary>
public sealed class CommandRegistry
{
    private readonly List<CommandDefinition> _commands = [];
    private readonly Dictionary<string, CommandDefinition> _byName =
        new(StringComparer.OrdinalIgnoreCase);
    private string[]? _names;

    /// <summary>The values a command's argument can take right now, by command name, for completion.</summary>
    internal Func<string, IReadOnlyList<string>> ArgumentValues { get; set; } = _ => [];

    /// <summary>Adds a command and its aliases, replacing any command with the same name.</summary>
    internal CommandRegistry Add(CommandDefinition command)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (_byName.TryGetValue(command.Name, out var existing))
        {
            _commands.Remove(existing);
            _byName.Remove(existing.Name);
            foreach (var alias in existing.Aliases)
            {
                if (_byName.TryGetValue(alias, out var owner) && owner == existing)
                {
                    _byName.Remove(alias);
                }
            }
        }

        _commands.Add(command);
        _byName[command.Name] = command;
        foreach (var alias in command.Aliases)
        {
            _byName[alias] = command;
        }

        _names = null;
        return this;
    }

    /// <summary>Looks up a command by its name or any alias.</summary>
    public bool TryGet(string name, out CommandDefinition command)
    {
        if (_byName.TryGetValue(name, out var found))
        {
            command = found;
            return true;
        }

        command = null!;
        return false;
    }

    /// <summary>One entry per command, in the order added.</summary>
    internal IReadOnlyList<CommandDefinition> Commands => _commands;

    /// <summary>Every completable name: each command's name followed by its aliases, in the order added.</summary>
    public IReadOnlyList<string> Names =>
        _names ??= [.. _commands.SelectMany(c => c.Aliases.Prepend(c.Name))];
}
