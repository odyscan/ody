namespace Odyssey.OpenCli.Output;

/// <summary>A count with its noun, as summary lines print it: "1 warning", "3 warnings".</summary>
internal static class Counted
{
    public static string Of(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>The phrase, or null for none, so a list of counts can leave out what is zero.</summary>
    public static string? IfAny(int count, string noun) => count > 0 ? Of(count, noun) : null;
}
