using NuGet.Versioning;

namespace Odyssey.NuGet.Discovery;

internal static class VersionRangeResolver
{
    /// <summary>The version a raw manifest version restores to offline, its range, and whether it is exact.</summary>
    /// <remarks>
    /// NuGet restore picks the lowest version that fits: <c>[1.2.3]</c> gives <c>1.2.3</c>, frozen; <c>1.2.3</c> and
    /// <c>[1.0,2.0)</c> give the floor, not frozen since a lock file may raise it; <c>(1.0.0,)</c>, <c>*</c> and
    /// <c>1.2.*</c> give null, and so does an MSBuild property such as <c>$(Version)</c>.
    /// </remarks>
    internal static (string? ResolvedVersion, string? Constraint, bool IsFrozen) Resolve(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (null, null, false);

        raw = raw.Trim();

        if (MsBuildProperties.HasReference(raw))
            return (null, raw, false);

        if (NuGetVersion.TryParse(raw, out _))
            return (NuGetEcosystem.CanonicalVersion(raw), null, false);

        if (!VersionRange.TryParse(raw, out var range))
            return (raw, null, false);

        if (range.IsFloating)
            return (null, raw, false);

        if (IsExactVersion(range))
            return (range.MinVersion!.ToNormalizedString(), raw, true);

        if (range.MinVersion is not null && range.IsMinInclusive)
            return (range.MinVersion.ToNormalizedString(), raw, false);

        return (null, raw, false);
    }

    private static bool IsExactVersion(VersionRange range) =>
        range.HasLowerAndUpperBounds && range.IsMinInclusive && range.IsMaxInclusive &&
        range.MinVersion == range.MaxVersion;
}
