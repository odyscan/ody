namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// How a release tag or changelog heading may spell a version: exactly, or with fewer or more trailing
/// <c>.0</c> parts (<c>4.6</c> = <c>4.6.0</c> = <c>4.6.0.0</c>). A pre-release or build suffix must match
/// exactly, which is why <c>VersionNormalizer</c> (it ignores build metadata) is not used.
/// </summary>
internal static class VersionSpellingExtensions
{
    extension(ReadOnlySpan<char> spelled)
    {
        /// <summary>
        /// Whether this spells <paramref name="version"/>: exactly, or when <paramref name="padded"/>, with
        /// other trailing <c>.0</c> parts. Callers try exact first, since an exact spelling beats a padded one.
        /// </summary>
        public bool Spells(string version, bool padded)
        {
            if (!padded)
                return spelled.Equals(version, StringComparison.OrdinalIgnoreCase);

            var spelledCore = Split(spelled, out var spelledSuffix);
            var versionCore = Split(version, out var versionSuffix);
            return TrimZeros(spelledCore).Equals(TrimZeros(versionCore), StringComparison.OrdinalIgnoreCase)
                && spelledSuffix.Equals(versionSuffix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>How many dot-separated numbers this spells before any suffix: 3 for <c>1.2.3-beta.1</c>.</summary>
        public int NumberCount() => Split(spelled, out _).Count('.') + 1;
    }

    extension(string version)
    {
        /// <summary>
        /// The other one- to four-part spellings of a version that ends in <c>.0</c>: <c>13</c>, <c>13.0</c> and
        /// <c>13.0.0.0</c> for <c>13.0.0</c>. None for <c>1.3.1</c>: each spelling costs a tag lookup, and it is
        /// the zeros that repositories drop or add.
        /// </summary>
        public IReadOnlyList<string> Paddings()
        {
            var core = Split(version, out var suffix);
            var trimmed = TrimZeros(core);
            if (trimmed.Length == core.Length)
                return [];

            var versionParts = core.Count('.') + 1;
            var spelling = trimmed.ToString();
            var paddings = new List<string>();
            for (var parts = trimmed.Count('.') + 1; parts <= MaxParts; parts++, spelling += ".0")
            {
                if (parts != versionParts)
                    paddings.Add(spelling + suffix.ToString());
            }

            return paddings;
        }

        /// <summary>Whether this is the first release of a major version, such as <c>8.0.0</c> or <c>8.0.0-beta.1</c>.</summary>
        public bool StartsMajor()
        {
            var major = TrimZeros(Split(version.TrimVersionPrefix(), out _));
            return !major.Contains('.') && major is not "0";
        }

        /// <summary>The version without one leading <c>v</c> or <c>V</c>, to match a heading or tag with or without it.</summary>
        public string TrimVersionPrefix() =>
            version.Length > 0 && (version[0] == 'v' || version[0] == 'V')
                ? version[1..]
                : version;
    }

    private const int MaxParts = 4;

    private static ReadOnlySpan<char> Split(ReadOnlySpan<char> version, out ReadOnlySpan<char> suffix)
    {
        var suffixStart = version.IndexOfAny('-', '+');
        suffix = suffixStart < 0 ? [] : version[suffixStart..];
        return suffixStart < 0 ? version : version[..suffixStart];
    }

    private static ReadOnlySpan<char> TrimZeros(ReadOnlySpan<char> core)
    {
        while (core.EndsWith(".0", StringComparison.Ordinal))
            core = core[..^2];
        return core;
    }
}
