using System.Text.RegularExpressions;
using Odyssey.Abstractions;

namespace Odyssey.Npm.PublicApi;

/// <summary>What a doc comment says about a name.</summary>
/// <param name="IsInternal">Whether it has <c>@internal</c>.</param>
/// <param name="Deprecated">The message of its <c>@deprecated</c>, empty when it gives none, or null without the tag.</param>
internal sealed partial record DocTags(bool IsInternal, string? Deprecated)
{
    private const int MaxMessageLength = 300;

    private static readonly DocTags None = new(false, null);

    public static DocTags Of(string doc)
    {
        if (doc.Length == 0)
            return None;

        var isInternal = false;
        string? deprecated = null;
        foreach (var tag in TagStart().Split(doc).Skip(1))
        {
            isInternal |= HasName(tag, "internal");
            if (deprecated is null && HasName(tag, "deprecated"))
                deprecated = Message(tag["deprecated".Length..]);
        }

        return isInternal || deprecated is not null ? new DocTags(isInternal, deprecated) : None;
    }

    private static bool HasName(string tag, string name) =>
        tag.StartsWith(name, StringComparison.Ordinal) && (tag.Length == name.Length || !char.IsLetterOrDigit(tag[name.Length]));

    private static string Message(string text)
    {
        var plain = Spaces().Replace(Link().Replace(LineStart().Replace(text, " "), "$1"), " ").Trim(' ', '-', ':');
        return plain.Length > MaxMessageLength ? $"{plain.Truncated(MaxMessageLength)}…" : plain;
    }

    [GeneratedRegex(@"[\r\n]\s*\*?", RegexOptions.NonBacktracking)]
    private static partial Regex LineStart();

    /// <summary>A tag starts a line. An <c>@</c> later in one, as in an example, is text.</summary>
    [GeneratedRegex(@"(?:^|[\r\n])[\s*]*@", RegexOptions.NonBacktracking | RegexOptions.ExplicitCapture)]
    private static partial Regex TagStart();

    [GeneratedRegex(@"\{@link(?:code|plain)?\s+([^{}]*)\}", RegexOptions.NonBacktracking)]
    private static partial Regex Link();

    [GeneratedRegex(@"\s+", RegexOptions.NonBacktracking)]
    private static partial Regex Spaces();
}
