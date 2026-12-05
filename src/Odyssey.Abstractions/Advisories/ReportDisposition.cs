namespace Odyssey.Abstractions.Advisories;

/// <summary>Where a change report goes, as decided by <see cref="FreezeSuppressionPolicy"/>.</summary>
public enum ReportDisposition
{
    /// <summary>Show the report. The integration is not fully frozen, so an update can still be acted on.</summary>
    Surface,

    /// <summary>Hold the report back: the integration is fully frozen and nothing pierces the freeze.</summary>
    Suppress,

    /// <summary>
    /// Show and flag the report: the integration is fully frozen, but a defect such as an advisory pierces
    /// the freeze.
    /// </summary>
    Override,
}
