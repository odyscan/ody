using System.CommandLine;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>The parser configuration the REPL uses for every line.</summary>
public static class ReplParser
{
    /// <summary>
    /// Returns a new configuration with response-file (<c>@</c>) expansion off, because real inputs such as
    /// <c>@angular/core</c> start with <c>@</c>. A new instance each call, since
    /// <see cref="ParserConfiguration"/> is not documented as safe to share across parallel parses.
    /// </summary>
    public static ParserConfiguration CreateConfiguration() => new()
    {
        ResponseFileTokenReplacer = null,
    };
}
