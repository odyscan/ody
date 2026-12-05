using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using NuGet.Versioning;

namespace Odyssey.Abstractions.Versioning;

public static partial class VersionNormalizer
{
    private static readonly string[] VersionPrefixes =
    [
        "release-",
        "version-",
        "rel-",
        "ver-",
        "r",
        "v"
    ];

    private const string PadFormat = "D10";

    private static VersionRank? Classify(string? versionString)
    {
        if (string.IsNullOrWhiteSpace(versionString))
        {
            return null;
        }

        var normalized = StripPrefix(versionString);

        if (TryParseVersion(versionString, out var parsed))
        {
            return new VersionRank(ParsedTier, NormalizeNuGetVersion(parsed.Version) + parsed.BuildKey);
        }

        return new VersionRank(LexicographicTier, CleanForLexicographic(normalized));
    }

    private sealed record ParsedVersion(NuGetVersion Version, string BuildKey);

    private static bool TryParseVersion(string version, [NotNullWhen(true)] out ParsedVersion? parsed) =>
        TryParseNuGet(StripPrefix(version), out parsed) || TryParsePathPrefixed(version.Trim(), out parsed);

    private static bool TryParseNuGet(string version, [NotNullWhen(true)] out ParsedVersion? parsed)
    {
        var (semVer, buildKey) = DashDateAsSemVer(version);
        parsed = NuGetVersion.TryParse(semVer, out var nugetVersion) ? new ParsedVersion(nugetVersion, buildKey) : null;
        return parsed is not null;
    }

    private static (string SemVer, string BuildKey) DashDateAsSemVer(string version)
    {
        var match = DashDate().Match(version);
        if (!match.Success)
        {
            return (version, "");
        }

        var (year, month, day) = (match.Groups["year"].Value, match.Groups["month"].Value, match.Groups["day"].Value);
        if (!IsValidDate(int.Parse(year), int.Parse(month), int.Parse(day)))
        {
            return (version, "");
        }

        var buildKey = "";
        var build = match.Groups["build"];
        if (build.Success && !TryKeyDateBuild(build.Value, out buildKey))
        {
            return (version, "");
        }

        var label = match.Groups["label"];
        var semVer = label.Success ? $"{year}.{month}.{day}-{label.Value}" : $"{year}.{month}.{day}";
        return (semVer, buildKey);
    }

    [GeneratedRegex("""
        ^(?<year>[0-9]{4})-(?<month>[0-9]{2})-(?<day>[0-9]{2})
        (?:
            -(?<label>[^+]+)
          | \.[^+]+
          | _(?<build>[0-9]+\.[0-9]+\.[0-9]+)
        )?
        (?:\+.+)?$
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex DashDate();

    private static bool TryKeyDateBuild(string build, out string key)
    {
        key = "";
        if (!Version.TryParse(build, out var parsed))
        {
            return false;
        }

        if (parsed != new Version(0, 0, 0))
        {
            key = $".{Pad(parsed.Major)}.{Pad(parsed.Minor)}.{Pad(parsed.Build)}";
        }

        return true;
    }

    private static bool TryParsePathPrefixed(string version, [NotNullWhen(true)] out ParsedVersion? parsed)
    {
        parsed = null;
        if (!version.Contains('/'))
        {
            return false;
        }

        var segments = version.Split('/');
        foreach (var segment in segments.Skip(IsPathPrefix(segments[0]) ? 1 : 0))
        {
            if (TryParseNuGet(StripPrefix(segment), out parsed))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPathPrefix(string segment) =>
        segment.Length > 1
        && segment[0] == 'v'
        && segment[1..].Split('.').All(part => part.Length > 0 && part.All(char.IsAsciiDigit));

    /// <summary>
    /// The sort key without its tier. Internal, for tests only: comparing keys across tiers is the bug the
    /// tiers prevent.
    /// </summary>
    internal static string? TryNormalize(string? versionString) => Classify(versionString)?.Key;

    private static string StripPrefix(string version)
    {
        var trimmed = version.Trim();

        foreach (var prefix in VersionPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[prefix.Length..];
            }
        }

        return trimmed;
    }

    private static string NormalizeNuGetVersion(NuGetVersion version)
    {
        var major = Pad(version.Major);
        var minor = Pad(version.Minor);
        var patch = Pad(version.Patch);
        var revision = Pad(version.Revision);

        return version.IsPrerelease
            ? $"{major}.{minor}.{patch}.{revision}.0{NormalizeReleaseIdentifiers(version.ReleaseLabels)}"
            : $"{major}.{minor}.{patch}.{revision}.1";
    }

    private static string Pad(int component) => component.ToString(PadFormat);

    private static string NormalizeReleaseIdentifiers(IEnumerable<string> labels) =>
        string.Join(".", labels.Select(label =>
            int.TryParse(label, out var numeric) ? Pad(numeric) : label.ToLowerInvariant()));

    private static bool IsValidDate(int year, int month, int day) =>
        year >= 1000 && year <= 9999
        && month >= 1 && month <= 12
        && day >= 1 && day <= DateTime.DaysInMonth(year, month);

    private static string CleanForLexicographic(string version) =>
        version
            .Replace(" ", "")
            .Replace("\t", "")
            .Replace("-", ".")
            .Replace("_", ".")
            .ToLowerInvariant();
}
