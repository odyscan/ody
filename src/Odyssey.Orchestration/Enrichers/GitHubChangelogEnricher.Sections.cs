using System.Text.RegularExpressions;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubChangelogEnricher
{
    /// <summary>
    /// The line that opens a version's section, in either dialect: a Markdown heading
    /// (<c>## [1.2.3] - 2024-01-01</c>) or a bare version line (<c>12.0.0 - 5 May 2025</c>).
    /// </summary>
    [GeneratedRegex(
        @"^(?<heading>#{2,3}\s+)?\[?v?(?<version>\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?)\]?(?<tail>.*)$",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionHeaderRegex();

    /// <summary>
    /// Punctuation a bare release line may have after its version (<c>12.0.0 - 5 May 2025</c>,
    /// <c>12.0.0: highlights</c>). Anything else after the number is prose.
    /// </summary>
    private const string ReleaseSeparators = "-–—:(,[";

    /// <summary>A four-digit lone number reads as a year heading (<c>## 2024</c>), not a major version.</summary>
    private const int MaxLoneVersionDigits = 3;

    /// <summary>
    /// True when the file names other versions but not this one, such as a release older than the file.
    /// Otherwise the file has the version and we failed to read it.
    /// </summary>
    private static bool IsOrdinaryAbsence(string[] lines, string version)
    {
        var sawOtherVersion = false;

        foreach (var line in lines)
        {
            var announced = AnnouncedVersion(line);
            if (announced.Length == 0)
                continue;
            if (announced.Spells(version, padded: true))
                return false;
            sawOtherVersion = true;
        }

        return sawOtherVersion;
    }

    /// <summary>
    /// Whether <paramref name="version"/> is older than every version the file names: its section was dropped from
    /// the file. Any other miss would repeat at the tag: a version the file skipped, or one under headings it cannot
    /// read, such as aws-sdk's <c># [3.1.0]</c>. A version that does not parse ranks below every other, so it is never older.
    /// </summary>
    private static bool IsOlderThanTheFile(string[] lines, string version)
    {
        if (!VersionNormalizer.IsParsed(version))
            return false;

        var named = lines.Select(AnnouncedVersion).Where(v => v.Length > 0).ToList();
        return named.Count > 0 && named.TrueForAll(v => VersionNormalizer.Compare(version, v) < 0);
    }

    /// <summary>
    /// The version a line names, in any dialect. Looser than the extractor on purpose: a heading it cannot
    /// parse (<c>## Release 2.0.0</c>) still names its version here.
    /// </summary>
    private static string AnnouncedVersion(string line)
    {
        if (ReadReleaseLine(line) is { } release)
            return release.Version;

        var heading = HeadingVersionRegex().Match(line);
        return heading.Success ? heading.Groups["version"].Value : string.Empty;
    }

    /// <inheritdoc cref="AnnouncedVersion"/>
    [GeneratedRegex(
        @"^#{2,3}\s+.*?\[?v?(?<version>\d+\.\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?)\]?",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex HeadingVersionRegex();

    /// <summary>
    /// The file's dialect, by majority of its release lines, so one stray heading does not decide it.
    /// </summary>
    private static ChangelogDialect DialectOf(string[] lines)
    {
        var headed = 0;
        var bare = 0;

        foreach (var line in lines)
        {
            if (ReadReleaseLine(line) is not { } release)
                continue;
            if (release.Headed)
                headed++;
            else
                bare++;
        }

        return headed > bare ? ChangelogDialect.Markdown : ChangelogDialect.Bare;
    }

    private enum ChangelogDialect
    {
        /// <summary>A release opens a line by itself: <c>12.0.0 - 5 May 2025</c>.</summary>
        Bare,

        /// <summary>A release is headed: <c>## [1.2.3] - 2024-01-01</c>.</summary>
        Markdown
    }

    /// <summary>The version a line announces in the given dialect, or empty when it announces none.</summary>
    private static string HeaderedVersion(string line, ChangelogDialect dialect) =>
        ReadReleaseLine(line) is { } release && release.Headed == (dialect == ChangelogDialect.Markdown)
            ? release.Version
            : string.Empty;

    /// <summary>The version a line announces and whether it is headed, or null when it announces none.</summary>
    private static ReleaseLine? ReadReleaseLine(string line)
    {
        var match = VersionHeaderRegex().Match(line);
        if (!match.Success)
            return null;

        var version = match.Groups["version"].Value;
        var headed = match.Groups["heading"].Success;
        var tail = match.Groups["tail"].Value;

        if (!version.Contains('.'))
            return headed && IsLoneVersion(version, tail) ? new ReleaseLine(version, Headed: true) : null;

        return headed || OpensARelease(tail) ? new ReleaseLine(version, headed) : null;
    }

    private readonly record struct ReleaseLine(string Version, bool Headed);

    /// <summary>
    /// Whether a lone number in a heading is a version: one the heading ends with or follows with a date, as
    /// in <c>## 13</c> or <c>## 13 (2025-11-19)</c>. <c>## 1: Setup</c>, the year <c>## 2024</c> and
    /// <c>## 13-beta</c> are not.
    /// </summary>
    private static bool IsLoneVersion(string number, string tail) =>
        number.Length <= MaxLoneVersionDigits
        && number.All(char.IsAsciiDigit)
        && (string.IsNullOrWhiteSpace(tail) || OpensARelease(tail) && tail.Any(char.IsAsciiDigit));

    private static bool IsReleaseHeader(string line, ChangelogDialect dialect) =>
        HeaderedVersion(line, dialect).Length > 0;

    private static bool OpensARelease(string tail)
    {
        var rest = tail.AsSpan().TrimStart();
        return rest.IsEmpty || ReleaseSeparators.Contains(rest[0]);
    }

    private static string? ExtractVersionSection(string[] lines, ChangelogDialect dialect, string version)
    {
        var startIndex = SectionStart(lines, dialect, version);
        if (startIndex < 0)
            return null;

        var contentLines = new List<string>();
        for (var i = startIndex + 1; i < lines.Length; i++)
        {
            if (IsReleaseHeader(lines[i], dialect))
                break;
            contentLines.Add(lines[i]);
        }

        var section = string.Join('\n', contentLines).Trim();
        return string.IsNullOrEmpty(section)
            ? lines[startIndex].Trim()
            : $"{lines[startIndex].Trim()}\n{section}";
    }

    /// <summary>The line of the heading that spells the version exactly, else of the first padded one; -1 for none.</summary>
    private static int SectionStart(string[] lines, ChangelogDialect dialect, string version)
    {
        var padded = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var announced = HeaderedVersion(lines[i], dialect);
            if (announced.Length == 0)
                continue;
            if (announced.Spells(version, padded: false))
                return i;
            if (padded < 0 && announced.Spells(version, padded: true))
                padded = i;
        }

        return padded;
    }
}
