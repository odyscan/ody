using System.IO.Enumeration;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Matches integration identifiers against an <c>--identifier</c> glob, so discovery and the store use
/// the same rule.
/// </summary>
internal static class GlobMatcher
{
    /// <summary>
    /// Whether all of <paramref name="value"/> matches <paramref name="pattern"/>, ignoring case. <c>*</c>
    /// matches any run of characters and <c>?</c> exactly one.
    /// </summary>
    public static bool IsMatch(string pattern, string value)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(value);
        return FileSystemName.MatchesSimpleExpression(pattern, value, ignoreCase: true);
    }
}
