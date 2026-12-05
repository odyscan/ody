namespace Odyssey.Reporting.Models;

/// <summary>How much attention an upgrade needs.</summary>
public enum Severity
{
    /// <summary>A patch bump, or the same version.</summary>
    Low,

    /// <summary>A minor bump, or versions that don't parse.</summary>
    Medium,

    /// <summary>A major bump.</summary>
    High,

    /// <summary>At least one breaking change.</summary>
    Critical
}
