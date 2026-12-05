using System.CommandLine;
using System.CommandLine.Parsing;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// The <c>--ecosystem</c> and <c>--identifier</c> options that build a <see cref="DiscoveryFilter"/>, shared
/// so every command reads them the same way.
/// </summary>
public sealed class DiscoveryFilterOptions
{
    /// <summary>The repeatable <c>--ecosystem</c> / <c>-e</c> option.</summary>
    public required Option<string[]> Ecosystem { get; init; }

    /// <summary>
    /// The repeatable <c>--identifier</c> / <c>-i</c> glob option. The old <c>--name</c> / <c>-n</c> still work
    /// as aliases.
    /// </summary>
    public required Option<string[]> Identifier { get; init; }

    /// <summary>Builds the options with each command's own help text.</summary>
    public static DiscoveryFilterOptions Create(string ecosystemDescription, string identifierDescription)
    {
        ArgumentException.ThrowIfNullOrEmpty(ecosystemDescription);
        ArgumentException.ThrowIfNullOrEmpty(identifierDescription);

        return new DiscoveryFilterOptions
        {
            Ecosystem = new Option<string[]>("--ecosystem", "-e")
            {
                Description = ecosystemDescription,
                AllowMultipleArgumentsPerToken = true,
            },
            Identifier = new Option<string[]>("--identifier", "-i", "--name", "-n")
            {
                Description = identifierDescription + " Repeat the option (-i a -i b) to match any of several patterns.",
            },
        };
    }

    public void AddTo(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Add(Ecosystem);
        command.Add(Identifier);
    }

    /// <summary>
    /// Builds the filter from the parsed values, dropping blank <c>--ecosystem</c> values. A blank
    /// <c>--identifier</c> would quietly mean "no filter", so it writes an error that starts with
    /// <paramref name="command"/> and returns <c>false</c>.
    /// </summary>
    public bool TryBuildFilter(
        ParseResult parseResult,
        TextWriter error,
        string command,
        out DiscoveryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (TryBuildFilter(parseResult, out filter, out var problem))
        {
            return true;
        }

        error.WriteLine($"{command}: {problem}");
        return false;
    }

    /// <summary>
    /// Builds the filter as above; on a usage error returns <c>false</c> with the error in
    /// <paramref name="problem"/>.
    /// </summary>
    public bool TryBuildFilter(ParseResult parseResult, out DiscoveryFilter filter, out string problem)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        filter = DiscoveryFilter.None;
        problem = string.Empty;

        var optionMissingAValue = new Option[] { Identifier, Ecosystem }
            .FirstOrDefault(o => !EveryUseHasAValue(parseResult, o));
        if (optionMissingAValue is not null)
        {
            problem = $"{optionMissingAValue.Name} needs a value each time it is given.";
            return false;
        }

        var identifierPatterns = parseResult.GetValue(Identifier) ?? [];
        if (identifierPatterns.Any(string.IsNullOrWhiteSpace))
        {
            problem = "--identifier cannot be blank; use --identifier \"*\" to select every integration.";
            return false;
        }

        var ecosystems = (parseResult.GetValue(Ecosystem) ?? [])
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .ToArray();

        filter = new DiscoveryFilter(ecosystems, identifierPatterns);
        return true;
    }

    /// <summary>
    /// The parser counts an option's values across all its uses, so <c>-i a -i</c> parses, and in
    /// <c>-i a -i --json</c> it takes <c>--json</c> as the second value. No package id or ecosystem key starts
    /// with <c>-</c>, so such a value is a swallowed option.
    /// </summary>
    private static bool EveryUseHasAValue(ParseResult parseResult, Option option)
    {
        var tokens = parseResult.Tokens;
        return !tokens
            .Select((token, index) => (token, index))
            .Any(t => t.token.Type == TokenType.Option
                && (t.token.Value == option.Name || option.Aliases.Contains(t.token.Value))
                && (t.index + 1 == tokens.Count
                    || tokens[t.index + 1].Type != TokenType.Argument
                    || tokens[t.index + 1].Value.StartsWith('-')));
    }
}
