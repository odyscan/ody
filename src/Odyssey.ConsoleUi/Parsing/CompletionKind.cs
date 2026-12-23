namespace Odyssey.ConsoleUi.Parsing;

internal enum CompletionKind
{
    None,

    /// <summary>The command name is still being typed.</summary>
    CommandName,

    /// <summary>
    /// The command name is complete. Suggestions are <c>"{command} {word}"</c> for each value its argument can
    /// take and each unused flag.
    /// </summary>
    Flag,
}
