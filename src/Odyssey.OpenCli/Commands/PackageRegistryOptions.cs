using System.CommandLine;

namespace Odyssey.OpenCli.Commands;

/// <summary>The options and usage checks that the <c>search</c> and <c>details</c> commands share.</summary>
internal static class PackageRegistryOptions
{
    public static Option<string> Registry(string description, string defaultRegistry) =>
        new("--registry", "-r")
        {
            Description = description,
            DefaultValueFactory = _ => defaultRegistry,
        };

    public static Option<int> Take() =>
        new("--take", "-t")
        {
            Description = "Maximum number of results to return.",
            DefaultValueFactory = _ => 20,
        };

    /// <summary>Reads <paramref name="argument"/>; when blank, returns <c>false</c> with the usage error.</summary>
    public static bool TryGetRequired(
        ParseResult parseResult,
        Argument<string> argument,
        string what,
        out string value,
        out string problem)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        value = parseResult.GetValue(argument) ?? string.Empty;
        problem = string.IsNullOrWhiteSpace(value) ? $"{what} is required." : string.Empty;
        return problem.Length == 0;
    }

    /// <summary>Reads <paramref name="take"/>; refuses a value below one with a usage error.</summary>
    public static bool TryGetTake(ParseResult parseResult, Option<int> take, out int value, out string problem)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        value = parseResult.GetValue(take);
        problem = value > 0 ? string.Empty : "--take must be greater than zero.";
        return problem.Length == 0;
    }
}
