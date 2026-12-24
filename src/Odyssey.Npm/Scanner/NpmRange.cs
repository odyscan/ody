using System.Globalization;
using System.Text.RegularExpressions;

namespace Odyssey.Npm.Scanner;

/// <summary>
/// An npm version range, read only for its lowest version and the majors it accepts. Prints as the publisher wrote it.
/// </summary>
internal sealed partial class NpmRange
{
    /// <summary>Longer ranges are not read: they would be quoted in a report, and a cut one reads as another range.</summary>
    private const int MaxLength = 100;

    private readonly string _text;
    private readonly IReadOnlyList<Majors> _majors;

    private NpmRange(string text, IReadOnlyList<Alternative> alternatives)
    {
        _text = text;
        Lowest = alternatives.Min(alternative => alternative.Lowest)!;
        _majors = [.. alternatives.Where(alternative => !alternative.IsPrerelease).Select(alternative => alternative.Majors)];
    }

    /// <summary>The lowest version the range accepts; 0.0.0 when it has no lower bound.</summary>
    public Version Lowest { get; }

    /// <summary>The range, or null when it is not a plain range, such as a tag or a URL.</summary>
    public static NpmRange? Parse(string text)
    {
        if (text.Length > MaxLength)
            return null;

        var alternatives = text.Split("||").Select(ParseAlternative).ToList();
        return alternatives.Contains(null) ? null : new NpmRange(text, [.. alternatives.OfType<Alternative>()]);
    }

    /// <summary>
    /// Whether <paramref name="baseline"/> accepts a major this range does not. An open end such as <c>&gt;=18</c> is
    /// followed only up to the highest major either range names, and 0 counts only when named. Pinned prereleases are left out.
    /// </summary>
    public bool DropsAMajorOf(NpmRange baseline)
    {
        if (_majors.Count == 0)
            return false;

        var highestNamed = _majors.Concat(baseline._majors).Max(majors => majors.HighestNamed);
        return baseline._majors.Any(accepted => _majors
            .Select(kept => (long)kept.Last + 1)
            .Append(accepted.FirstMeant)
            .Any(major => major >= accepted.FirstMeant && major <= Math.Min(accepted.Last, highestNamed) && !Accepts(major)));
    }

    private bool Accepts(long major) => _majors.Any(kept => major >= kept.First && major <= kept.Last);

    public override string ToString() => _text;

    private static Alternative? ParseAlternative(string text)
    {
        var comparators = HyphenRange().Replace(SpaceAfterOperator().Replace(text.Trim(), "$1"), ">=$1 <=$2")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = new Alternative(new Version(0, 0, 0), int.MaxValue, IsPrerelease: false);
        foreach (var comparator in comparators)
        {
            var match = Comparator().Match(comparator);
            if (!match.Success)
                return null;

            result = Narrowed(result, match);
        }

        return result;
    }

    private static Alternative Narrowed(Alternative range, Match comparator)
    {
        if (!comparator.Groups["major"].Success)
            return range;

        var version = new Version(Number(comparator, "major"), Number(comparator, "minor"), Number(comparator, "patch"));
        var op = comparator.Groups["op"].Value;
        var from = op == ">" ? FirstAbove(version, comparator) : version;
        var lowest = from > range.Lowest ? from : range.Lowest;
        return op switch
        {
            ">" or ">=" => range with { Lowest = lowest },
            "<" when version is { Minor: 0, Build: 0 } => range with { LastMajor = Math.Min(range.LastMajor, version.Major - 1) },
            "<" or "<=" => range with { LastMajor = Math.Min(range.LastMajor, version.Major) },
            _ => new Alternative(
                lowest, Math.Min(range.LastMajor, version.Major), op is "" or "=" && comparator.Groups["pre"].Success),
        };
    }

    /// <summary>The first version past everything the comparator names: <c>&gt;18</c> starts at 19.0.0.</summary>
    private static Version FirstAbove(Version version, Match comparator) =>
        comparator.Groups["pre"].Success ? version
        : comparator.Groups["patch"].Success ? new Version(version.Major, version.Minor, version.Build + 1)
        : comparator.Groups["minor"].Success ? new Version(version.Major, version.Minor + 1, 0)
        : new Version(version.Major + 1, 0, 0);

    private static int Number(Match comparator, string part) =>
        comparator.Groups[part] is { Success: true } number ? int.Parse(number.ValueSpan, CultureInfo.InvariantCulture) : 0;

    private sealed record Alternative(Version Lowest, int LastMajor, bool IsPrerelease)
    {
        public Majors Majors => new(Lowest.Major, LastMajor, HasLowerLimit: Lowest > new Version(0, 0, 0));
    }

    private readonly record struct Majors(int First, int Last, bool HasLowerLimit)
    {
        /// <summary>Without 0 when the range has no lower limit: <c>*</c> does not say that 0.x is supported.</summary>
        public int FirstMeant => First == 0 && Last > 0 && !HasLowerLimit ? 1 : First;

        public int HighestNamed => Last == int.MaxValue ? First : Last;
    }

    [GeneratedRegex(@"^(?<op>>=|<=|>|<|=|\^|~>?|)v?(?:[xX*]|(?<major>\d{1,9}))(?:\.(?:[xX*]|(?<minor>\d{1,9})))?(?:\.(?:[xX*]|(?<patch>\d{1,9})))?(?<pre>-[\w.-]+)?(?:\+[\w.-]+)?$", RegexOptions.ExplicitCapture)]
    private static partial Regex Comparator();

    [GeneratedRegex(@"(>=|<=|>|<|=|\^|~>?)\s+")]
    private static partial Regex SpaceAfterOperator();

    [GeneratedRegex(@"^(\S+)\s+-\s+(\S+)$")]
    private static partial Regex HyphenRange();
}
