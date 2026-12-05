namespace Odyssey.ConsoleUi.Parsing;

internal enum CompletionKind
{
    None,

    /// <summary>The command name is still being typed.</summary>
    CommandName,

    /// <summary>The command name is complete. Suggestions are <c>"{command} {flag}"</c> for its unused flags.</summary>
    Flag,
}
