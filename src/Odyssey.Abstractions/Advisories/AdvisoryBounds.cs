namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// Size limits on advisory text from an external feed, applied with <see cref="BoundedTextExtensions"/>. A value over
/// a limit never turns a vulnerable version clean. Stored values may predate a limit, so code that rebuilds a
/// <see cref="SecurityAdvisory"/> from storage applies it again.
/// </summary>
public static class AdvisoryBounds
{
    /// <summary>
    /// Longest advisory id accepted. Real ids are about twenty characters. An id is an identity, so it is
    /// never trimmed to fit.
    /// </summary>
    public const int MaxIdLength = 128;

    /// <summary>
    /// Longest severity accepted. Fits the longest legal CVSS v4 vector, which is stored when a source
    /// states no band.
    /// </summary>
    public const int MaxSeverityLength = 512;

    public const int MaxFixedVersionLength = 256;

    /// <summary>
    /// Longest summary kept; the rest is dropped. OSV asks for under 120 characters, so a real one fits.
    /// </summary>
    public const int MaxSummaryLength = 1024;

    /// <summary>
    /// Most advisories kept for one version. The worst real packages carry twenty to forty, and a capped
    /// list still reports the version as vulnerable.
    /// </summary>
    public const int MaxAdvisoriesPerVersion = 100;
}
