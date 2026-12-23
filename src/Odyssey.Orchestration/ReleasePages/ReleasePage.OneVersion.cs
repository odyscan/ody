using System.Text.RegularExpressions;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.ReleasePages;

internal sealed partial class ReleasePage
{
    private static readonly char[] WordSeparators = [' ', '\n', '/'];

    private static readonly char[] Punctuation = ['.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '"', '\''];

    /// <summary>
    /// Whether the whole page is about <paramref name="version"/> and no other: its title, or else its address, spells
    /// that version in full, except for zeros at the end. Every patch of 5.8 may link to the article about 5.8.0.
    /// </summary>
    public bool IsArticleOnlyAbout(string version) =>
        !ListsVersions
        && !IsEmpty
        && (version.Contains('-') ? HasWord(_title, version) || HasWord(_path, version) : NamesOnly(version));

    private bool NamesOnly(string stableVersion)
    {
        var inTitle = NumbersRegex().Matches(_title);
        if (inTitle.Any(IsPrerelease))
            return false;

        var dotted = inTitle.Where(IsDotted).ToList();
        return dotted.Count > 0
            ? AllSpell(dotted, stableVersion)
            : AllSpell(inTitle, stableVersion)
                || AllSpell([.. NumbersRegex().Matches(_path).Where(named => IsDotted(named) && !IsDate(named))], stableVersion);
    }

    private static bool AllSpell(IReadOnlyCollection<Match> named, string stableVersion) =>
        named.Count > 0
        && named.All(number => !IsPrerelease(number)
            && number.Value.Replace('-', '.').AsSpan().Spells(stableVersion, padded: true));

    private static bool IsPrerelease(Match named) => named.Groups["prerelease"].Success;

    private static bool IsDotted(Match named) => named.Groups["minor"].Success;

    /// <summary><c>2025-12</c>, as a blog puts before a post's name.</summary>
    private static bool IsDate(Match named) => named.Groups["major"].Length == 4 && named.Value[4] == '-';

    private static bool HasWord(string text, string prerelease) =>
        text.Split(WordSeparators)
            .Any(word => word.Trim(Punctuation).TrimVersionPrefix().Equals(prerelease, StringComparison.OrdinalIgnoreCase));
}
