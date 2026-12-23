using System.Text.RegularExpressions;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// A line that may open a release: <c>## [1.2.3] - 2024-01-01</c>, <c>12.0.0 - 5 May 2025</c> or
/// <c>## NUnit 4.0.0</c>. <c>Level</c> is 0 for a line that is no Markdown heading, <c>Wording</c> is the text
/// before the version, and <c>Tail</c> the text after it.
/// </summary>
internal sealed partial record ChangelogHeading(string Version, int Level, string Wording, string Tail)
{
    /// <summary>
    /// Punctuation a release line may have after its version (<c>12.0.0 - 5 May 2025</c>, <c>12.0.0: highlights</c>,
    /// <c>9.13.6 / 2026-12-15</c>). Anything else after a bare number is prose.
    /// </summary>
    internal const string ReleaseSeparators = "-–—:(,[/";

    /// <summary>A four-digit lone number reads as a year heading (<c>## 2024</c>), not a major version.</summary>
    private const int MaxLoneVersionDigits = 3;

    /// <summary>How much of a line is read. A changelog is untrusted, and one line of it may be megabytes long.</summary>
    private const int MaxHeadingChars = 500;

    private const string SuffixPattern = @"(?:[-+][0-9A-Za-z.-]+)?";

    /// <summary>What follows a version that is not prose.</summary>
    private const string EndPattern = @"(?=\]?\s*(?:$|[" + ReleaseSeparators + "]))";

    public bool IsHeaded => Level > 0;

    /// <summary>Whether words other than "Version" or "Release" stand before the version, so it may be another product's.</summary>
    public bool IsWorded => Wording.Length > 0
        && !Wording.Equals("Version", StringComparison.OrdinalIgnoreCase)
        && !Wording.Equals("Release", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the heading reads as a release at any depth: a full version, alone or with a date or link after it.
    /// <c>#### 1.1</c> and <c>#### 4.7.2 (net framework)</c> are likelier part of a release's notes.
    /// </summary>
    public bool IsFullRelease =>
        (Version.Count('.') >= 2 || Version.Contains('-')) && (string.IsNullOrWhiteSpace(Tail) || HasDateOrLink(Tail));

    /// <summary>The release a line opens, or null. A worded one is only a candidate: the file decides.</summary>
    public static ChangelogHeading? Read(string line)
    {
        line = Truncate(line);
        if (PlainRegex().Match(line) is { Success: true } plain)
        {
            var heading = FromMatch(plain);
            return heading.IsPlainRelease() ? heading : null;
        }

        return WordedRegex().Match(line) is { Success: true } worded && FromMatch(worded) is var candidate && OpensARelease(candidate.Tail)
            ? candidate
            : null;
    }

    public static string Truncate(string line) => line.Length <= MaxHeadingChars ? line : line[..MaxHeadingChars];

    /// <summary>Whether <paramref name="next"/> is a prerelease of this version listed under it, so part of its notes.</summary>
    public bool NestsPrerelease(ChangelogHeading next) =>
        next.Level > Level
        && next.Version.IndexOf('-') is > 0 and var suffixStart
        && next.Version.AsSpan(0, suffixStart).Spells(Version, padded: true);

    /// <summary>Whether this is <paramref name="version"/> with other trailing zeros, or <c>rc1</c> for <c>rc.1</c>.</summary>
    public bool Spells(string version) =>
        WithoutPrereleaseDot(Version).AsSpan().Spells(WithoutPrereleaseDot(version), padded: true);

    private static string WithoutPrereleaseDot(string version) =>
        version.Contains('-') ? PrereleaseDotRegex().Replace(version, string.Empty) : version;

    private static ChangelogHeading FromMatch(Match match)
    {
        var heading = new ChangelogHeading(
            match.Groups["version"].Value,
            match.Groups["hashes"].Length,
            match.Groups["wording"].Value,
            match.Groups["tail"].Value);

        return heading.IsHeaded ? heading.WithWordsRead() : heading;
    }

    private ChangelogHeading WithWordsRead()
    {
        var text = Version + Tail;
        if (PrereleaseWordRegex().Match(text) is { Success: true } prerelease)
        {
            var word = prerelease.Groups["candidate"].Success ? "rc" : prerelease.Groups["word"].Value;
            return this with
            {
                Version = $"{prerelease.Groups["core"].Value}-{word}{prerelease.Groups["number"].Value}",
                Tail = text[prerelease.Length..],
            };
        }

        return FinalWordRegex().Match(Tail) is { Success: true } final ? this with { Tail = Tail[final.Length..] } : this;
    }

    private bool IsPlainRelease() => Version.Contains('.')
        ? Level switch
        {
            0 => OpensARelease(Tail),
            2 or 3 => true,
            _ => !StartsWithLetter(Tail),
        }
        : Level is 2 or 3 && IsLoneVersion(Version, Tail);

    /// <summary>
    /// Whether a lone number in a heading is a version: one the heading ends with or follows with a date, as
    /// in <c>## 13</c> or <c>## 13 (2025-11-19)</c>. <c>## 1: Setup</c>, the year <c>## 2024</c> and
    /// <c>## 13-beta</c> are not.
    /// </summary>
    private static bool IsLoneVersion(string number, string tail) =>
        number.Length <= MaxLoneVersionDigits
        && number.All(char.IsAsciiDigit)
        && (string.IsNullOrWhiteSpace(tail) || OpensARelease(tail) && HasDateOrLink(tail));

    private static bool HasDateOrLink(string tail) => !StartsWithLetter(tail) && tail.Any(char.IsAsciiDigit);

    private static bool OpensARelease(string tail)
    {
        var rest = tail.AsSpan().TrimStart();
        return rest.IsEmpty || ReleaseSeparators.Contains(rest[0]) && !UnspacedSlashRegex().IsMatch(tail);
    }

    private static bool StartsWithLetter(string tail)
    {
        var rest = tail.AsSpan().TrimStart();
        return !rest.IsEmpty && char.IsLetter(rest[0]);
    }

    /// <summary>
    /// Whether the heading names <paramref name="version"/> beside its first one: in a list (<c># 1.6.0, 1.6.1</c>), or
    /// as a stable version of a range within one major (<c>## 5.0.0 – 5.0.3</c>).
    /// </summary>
    public bool AlsoNames(string version) =>
        !IsWorded && (ListRegex().Match(Tail) is { Success: true } list
            ? list.Groups["version"].Captures.Any(other => !IsDate(other.Value) && other.ValueSpan.Spells(version, padded: true))
            : RangeRegex().Match(Tail) is { Success: true } range && IsInRange(version, range.Groups["end"].Value));

    private bool IsInRange(string version, string end) =>
        !IsDate(end)
        && (!version.Contains('-') || end.AsSpan().Spells(version, padded: true))
        && VersionNormalizer.IsParsed(version)
        && Major(Version) == Major(end)
        && VersionNormalizer.Compare(Version, version) <= 0
        && VersionNormalizer.Compare(version, end) <= 0;

    private static string Major(string version) => version.Split('.', 2)[0];

    private static bool IsDate(string number) => DottedDateRegex().IsMatch(number);

    [GeneratedRegex(
        @"^(?:(?<hashes>#{1,6})(?>\s+))?\[?v?(?<version>\d+(?:\.\d+)*" + SuffixPattern + @")\]?(?<tail>.*)$",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainRegex();

    /// <summary>
    /// A heading with one to three words before the version. Words such as "since" and "from" name the version the
    /// text compares with, not the one it is about.
    /// </summary>
    [GeneratedRegex(
        @"^(?<hashes>#{1,6})(?>\s+)\[?(?!.*\b(?:since|from|between|before|after|until|to)\s+v?\d)"
        + @"(?<wording>[\p{L}\d][\p{L}\d.]*(?: [\p{L}\d][\p{L}\d.]*){0,2}) v?(?<version>\d+(?:\.\d+)+" + SuffixPattern + @")\]?(?<tail>.*)$",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordedRegex();

    /// <summary>A prerelease written as words: <c>6.0 RC1</c>, <c>6.0-Preview 1</c>, <c>6.0 Release Candidate 1</c>.</summary>
    [GeneratedRegex(
        @"^(?<core>\d+(?:\.\d+)*)(?:\s+(?:(?<word>alpha|beta|preview|rc)|(?<candidate>release candidate))[ .]?|-(?<word>alpha|beta|preview|rc) (?=\d))(?<number>\d+)?"
        + EndPattern,
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex PrereleaseWordRegex();

    /// <summary><c>3.0.0 Final Release</c> is 3.0.0.</summary>
    [GeneratedRegex(@"^\s+final(?: release)?" + EndPattern, RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FinalWordRegex();

    [GeneratedRegex(@"(?<=-[a-z]+)\.(?=\d+$)", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PrereleaseDotRegex();

    /// <summary><c>1.5/2.0 ratio</c> is prose, while <c>1.5/2026-01-01</c> is a release with its date.</summary>
    [GeneratedRegex(@"^/(?!\s|\d{4}\b)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnspacedSlashRegex();

    [GeneratedRegex(
        @"^(?:\s*[,/]\s*v?(?<version>\d+(?:\.\d+)+" + SuffixPattern + "))+" + EndPattern,
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListRegex();

    [GeneratedRegex(
        @"^\s*(?:[-–—]|to\b|through\b)\s*v?(?<end>\d+(?:\.\d+)+" + SuffixPattern + ")" + EndPattern,
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex RangeRegex();

    /// <summary><c>5.12.2026</c>, a date where a second version could stand.</summary>
    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}\.\d{4}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DottedDateRegex();
}
