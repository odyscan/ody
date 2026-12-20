namespace Odyssey.Reporting.Models;

/// <summary>How much attention an upgrade needs.</summary>
public enum Severity
{
    /// <summary>A patch bump, or the same version.</summary>
    Low,

    /// <summary>A minor bump, a breaking bump whose notes show no break, or versions that don't parse.</summary>
    Medium,

    /// <summary>
    /// A breaking bump (a major, or the leftmost non-zero part below 1.0) with migration steps, or whose first
    /// release has no notes.
    /// </summary>
    High,

    /// <summary>At least one breaking change.</summary>
    Critical
}
