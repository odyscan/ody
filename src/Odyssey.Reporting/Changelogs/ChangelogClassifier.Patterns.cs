using System.Text.RegularExpressions;

namespace Odyssey.Reporting.Changelogs;

internal static partial class ChangelogClassifier
{
    /// <summary>
    /// Changelog bodies are third-party input, so every pattern here runs with a timeout. It matches the
    /// enricher that fetched the text.
    /// </summary>
    private const int MatchTimeoutMs = 1000;

    private const int MaxSectionNameWords = 2;

    /// <summary>A longer entry says more than which files went, and a long run of spaces makes the pattern slow.</summary>
    private const int MaxFileRemovalLength = 300;

    private const string ListItemPrefix = @"(?:[-*+]\s+|\d+[.)]\s+)";

    /// <summary>Bold or italic emphasis, which changelogs wrap their labels in.</summary>
    private const string Emphasis = @"(?:\*{1,2}|_{1,2})?";

    /// <summary>
    /// The end of a word, allowing closing <c>_</c> emphasis: <c>\b</c> fails before it, since <c>_</c> is a
    /// word character. <c>_remove_cache</c> still doesn't end at <c>remove</c>.
    /// </summary>
    private const string WordEnd = @"(?=_{0,2}(?![\p{L}\p{N}_]))";

    /// <summary>
    /// A category label opening a bullet, optionally emphasised: <c>* Change - Removed …</c>. At most two
    /// words before the dash, or the rule turns into "a category word somewhere left of a dash".
    /// </summary>
    private const string CategoryLabel =
        @"(?<label>[\p{L}][\p{L}\p{N}']*(?:\s+[\p{L}\p{N}']+)?)"
        + Emphasis
        + @"\s+[-–—]\s+";

    /// <summary>The start of an entry: its list marker, if it has one, and after a marker also a category label.</summary>
    private const string EntryStart = "(?:" + ListItemPrefix + "(?:" + Emphasis + CategoryLabel + ")?)?";

    /// <summary>Verbs that count in any document, past tense so they describe what a release did.</summary>
    private const string PastVerbs = "Added|New|Introduced|Implemented|Removed|Dropped|Deprecated|Obsoleted";

    /// <summary>
    /// Present-tense forms, which count only in a bare entry list. Elsewhere "Remove the old key" is as
    /// likely to be an instruction to the reader as a description of the release.
    /// </summary>
    private const string PresentVerbs =
        "Adds?|Introduces?|Implements?|Removes?|Drops?|Deprecates?|Obsoletes?";

    /// <summary>The package a monorepo's entry is about, such as jest's <c>`[jest-config]`</c>.</summary>
    private const string PackageTag = @"(?:`?\[[^\]`]+\]`?\s+)";

    private const string UnusedOrOld =
        "(?:the|an?|all|any|some|old|legacy|unused|unnecessary|unneeded|additional|extra|obsolete|outdated|stale"
        + "|redundant|duplicate|leftover|remaining|unit|integration)";

    /// <summary>
    /// Files no caller can depend on. A bare <c>`docs`</c> in backticks is left out, since it can be an option's name.
    /// </summary>
    private const string FileOutsideTheApi =
        @"(?:`(?:docs|tests?|examples?|benchmarks?)/`"
        + "|`?(?:readme|changelog)(?:\\.md)?`?"
        + @"|`?(?:makefile|\.(?:editorconfig|npmignore|gitignore|gitattributes|travis\.yml))`?(?:\s+files?)?"
        + @"|(?:markdown|documentation|docs?|tests?|examples?|benchmarks?|ci)"
        + @"\s+(?:files?|folders?|director(?:y|ies)|scripts?|cases?|suites?)"
        + "|(?:documentation|docs|tests|examples|benchmarks)/?)";

    /// <summary>Who made a change or where: <c>(thanks @x)</c>, a pull request, a commit link, <c>by @x in https://…</c>.</summary>
    private const string Attribution =
        @"(?:\s+\((?:thanks\s+(?:to\s+)?@[\w-]+|#\d+|\[(?:#\d+|[0-9a-f]{7,40})\]\([^()\s]+\))\)"
        + @"|\s+by\s+@[\w-]+(?:\s+in\s+https:\S+)?)";

    [GeneratedRegex(
        @"^(?<hashes>#{1,6})\s+(?<text>.+)$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^(?:```|~~~)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex CodeFenceRegex();

    [GeneratedRegex(@"[\p{L}\p{N}']+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex FirstWordRegex();

    [GeneratedRegex("^" + ListItemPrefix, RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex ListItemRegex();

    /// <summary>
    /// A break announcement opening its line: <c>**[BREAKING]**</c> or <c>BREAKING CHANGE:</c>. Only the
    /// position makes it a marker, so "contains no breaking change" and a "[Breaking Changes](#…)" link
    /// don't match, and neither does "Breaking changes: none". A package tag may come before it.
    /// </summary>
    [GeneratedRegex(
        "^" + EntryStart + PackageTag + "?" + Emphasis
        + @"(?:\[\s*" + Emphasis + "BREAKING(?:[ -]CHANGES?)?" + Emphasis + @"\s*\](?!\()"
        + "|" + @"BREAKING(?:[ -]CHANGES?)?" + Emphasis + @"\s*:(?!" + Emphasis + @"\s*(?:none|nothing|n/?a)\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex BreakingMarkerRegex();

    /// <summary>
    /// An instruction to the consumer, opening its line, so "No manual intervention is required" doesn't
    /// match. Bare <c>upgrade</c> / <c>migrate</c> are left out: "Upgraded the bundled zlib" is no step.
    /// </summary>
    [GeneratedRegex(
        "^" + EntryStart + Emphasis
        + "(?:action required|manual intervention|you must|to migrate)" + WordEnd,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex ImperativeRegex();

    /// <summary>
    /// A category verb opening the bullet, or opening the sentence after a category label. The list
    /// marker is required ("Removed APIs are documented in the guide" is a sentence), and so is text after
    /// the verb, which keeps a bare <c>**Removed**</c> pseudo-heading out.
    /// </summary>
    [GeneratedRegex(
        "^" + ListItemPrefix + "(?:" + Emphasis + CategoryLabel + ")?" + Emphasis
        + "(?<verb>" + PastVerbs + ")" + WordEnd + @"(?![*_\s]*$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex VerbPositionRegex();

    /// <summary>
    /// The verb rule inside a bare entry list: every line there is already an entry, so the marker is
    /// optional and the present tense counts too.
    /// </summary>
    [GeneratedRegex(
        "^" + ListItemPrefix + "?" + Emphasis
        + "(?<verb>" + PastVerbs + "|" + PresentVerbs + ")" + WordEnd + @"(?![*_\s]*$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex BareEntryVerbRegex();

    /// <summary>
    /// The rest of a line after "Removed", when documentation, tests or repository files are all it names. It must match
    /// to the end: any other text can name a real break, as in "Remove tests; rename foo to bar".
    /// </summary>
    [GeneratedRegex(
        @"^[*_]*\s+(?:" + UnusedOrOld + @"\s+)*" + FileOutsideTheApi
        + @"(?:(?:\s*,\s*(?:and\s+)?|\s+(?:and|or)\s+)(?:" + UnusedOrOld + @"\s+)*" + FileOutsideTheApi + ")*"
        + @"(?:\s+from\s+(?:the\s+)?(?:(?:npm|nuget|published)\s+)?(?:package|tarball|repo|repository))?"
        + Attribution + @"*\s*\.?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex OnlyFilesOutsideTheApiRegex();

    /// <summary>
    /// A category label opening a bullet, matched on its own so the label can name the category
    /// (<c>* Fix - …</c>).
    /// </summary>
    [GeneratedRegex(
        "^" + ListItemPrefix + Emphasis + CategoryLabel,
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex LabelledEntryRegex();

    /// <summary>
    /// A bullet that is only a label of one or two words and a colon (<c>- **Breaking:**</c>). It is not an
    /// entry: it names the section of the items under it.
    /// </summary>
    [GeneratedRegex(
        "^" + ListItemPrefix + Emphasis + @"(?<label>[\p{L}][\p{L}\p{N}']*(?:[ -][\p{L}\p{N}']+)?)"
        + Emphasis + @"\s*:\s*" + Emphasis + "$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex LabelBulletRegex();

    /// <summary>
    /// A heading that ends in the break it announces, such as "Correctness Fixes and Breaking Changes", or TypeScript's
    /// "Notable Behavioral Changes".
    /// </summary>
    [GeneratedRegex(
        @"^(?!.*\b(?:no|non|not|without|avoid)\b)(?:.*\bbreaking|(?:\p{L}+\s+)?behaviou?ral)\s+changes:?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex BreakingHeadingRegex();

    /// <summary>GitHub's "New Contributors" heading, after any emoji the first-word read also skips.</summary>
    [GeneratedRegex(
        @"^[^\p{L}\p{N}']*new\s+contributors?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex NewContributorsRegex();

    /// <summary>The "Major Changes" heading, which changesets writes above a release's breaking changes.</summary>
    [GeneratedRegex(
        @"^[^\p{L}\p{N}']*major\s+changes?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex MajorChangesRegex();

    /// <summary>
    /// A release opening a line by itself: the line ends after the version or goes on with punctuation, so
    /// <c>2.5x faster startup</c> and <c>1.2.3 was skipped</c> are prose. Must accept the same forms as
    /// <c>ChangelogHeading</c> in the scanner, or a bare section it hands over is left unclassified.
    /// </summary>
    [GeneratedRegex(@"^\[?v?\d+(?:\.\d+)+\S*\s*(?:[-–—(:,\[/]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex BareReleaseLineRegex();

    /// <summary>A conventional-commit prefix, the shape GitHub's auto-generated release notes use.</summary>
    [GeneratedRegex(
        "^" + EntryStart + @"(?<type>[A-Za-z]+)(?:\([^)]*\))?(?<bang>!)?:\s",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMs)]
    private static partial Regex ConventionalPrefixRegex();
}
