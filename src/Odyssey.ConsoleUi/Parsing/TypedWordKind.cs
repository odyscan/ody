namespace Odyssey.ConsoleUi.Parsing;

/// <summary>What one word of a typed line is, read against the command registry.</summary>
public enum TypedWordKind
{
    /// <summary>Part of a command name, or of a group of commands (<c>report</c> in <c>report show</c>).</summary>
    Command,

    /// <summary>A flag the command accepts, or any flag after an unknown command (not judged).</summary>
    Flag,

    /// <summary>Any other word after the command, including a negative number such as <c>-1</c>.</summary>
    Value,

    /// <summary>An unknown command word, or a flag the command does not accept.</summary>
    Unknown,
}
