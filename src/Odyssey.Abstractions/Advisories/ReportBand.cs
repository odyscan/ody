namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// A report's grade, worst last. A caller maps it onto its own severity enum by name, through
/// <see cref="ReportBandExtensions"/>.
/// </summary>
public enum ReportBand
{
    Low,
    Medium,
    High,
    Critical
}
