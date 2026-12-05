namespace Odyssey.Abstractions.Reporting;

/// <summary>A change report's statement that the target's license differs from the baseline's.</summary>
public sealed record LicenseChange(string From, string To)
{
    /// <summary>
    /// The change between two licenses, or null when they match ignoring case or either is missing. A
    /// license that only appears or vanishes is skipped, since a NuGet move from a license URL to SPDX would
    /// read as one.
    /// </summary>
    public static LicenseChange? Between(string? from, string? to) =>
        string.IsNullOrWhiteSpace(from)
        || string.IsNullOrWhiteSpace(to)
        || string.Equals(from, to, StringComparison.OrdinalIgnoreCase)
            ? null
            : new LicenseChange(from, to);
}
