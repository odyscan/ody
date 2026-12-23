namespace Odyssey.Reporting.Models;

/// <summary>How much attention an upgrade needs.</summary>
public enum Severity
{
    /// <summary>A patch bump, or the same version.</summary>
    Low,

    /// <summary>
    /// A minor bump, a breaking bump whose notes show no break and that has no migration guide for its major, or
    /// versions that don't parse.
    /// </summary>
    Medium,

    /// <summary>
    /// A breaking bump (a major, or the leftmost non-zero part below 1.0) with migration steps, whose first release
    /// has no notes, or with a migration guide for a crossed major, or when a guide or prerelease notes could not be read.
    /// </summary>
    High,

    /// <summary>At least one breaking change.</summary>
    Critical
}
