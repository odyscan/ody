namespace Odyssey.Reporting.Models;

/// <summary>How much attention an upgrade needs.</summary>
public enum Severity
{
    /// <summary>A patch bump, or the same version.</summary>
    Low,

    /// <summary>A minor bump, a major bump whose notes show no break, or versions that don't parse.</summary>
    Medium,

    /// <summary>A major bump with migration steps, or whose major release has no notes.</summary>
    High,

    /// <summary>At least one breaking change.</summary>
    Critical
}
