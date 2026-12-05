using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Parsing;

/// <summary>One completion pass. <see cref="Command"/> is set for flag completion.</summary>
internal sealed record CompletionResult(
    CompletionKind Kind, CommandDefinition? Command, IReadOnlyList<string> Suggestions)
{
    public static CompletionResult None { get; } = new(CompletionKind.None, null, []);
}
