using System.Text.RegularExpressions;

namespace Odyssey.Npm.Discovery;

internal static partial class NpmVersionConstraintResolver
{
    /// <summary>Splits a <c>package.json</c> version spec into an exact version or a constraint.</summary>
    /// <remarks>
    /// Only a full three-part version (also <c>=1.2.3</c> or <c>v1.2.3</c>) is exact. <c>1.2</c>, ranges, tags and
    /// <c>workspace:</c> specs are not: npm installs the highest match, so a range has no version without a lock file.
    /// </remarks>
    /// <returns>The exact version with <c>IsFrozen</c> true, or the trimmed spec as <c>Constraint</c>.</returns>
    internal static (string? ResolvedVersion, string? Constraint, bool IsFrozen) Resolve(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (null, null, false);

        var trimmed = raw.Trim();

        var core = trimmed;
        if (core.StartsWith('='))
            core = core[1..].Trim();
        if (core.Length > 1 && core[0] is 'v' or 'V' && char.IsAsciiDigit(core[1]))
            core = core[1..];

        return ExactSemver().IsMatch(core)
            ? (core, null, true)
            : (null, trimmed, false);
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z][0-9A-Za-z.-]*)?(\+[0-9A-Za-z][0-9A-Za-z.-]*)?$")]
    private static partial Regex ExactSemver();
}
