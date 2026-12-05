namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// A published vulnerability (a CVE or GHSA advisory) affecting a package version. <c>Severity</c> is for display
/// only: a band, a raw CVSS vector when that is all the source gives, or empty; it never decides a freeze.
/// <c>CvssScore</c> is set only when the source stated a number. Empty text fields mean unknown: an empty
/// <c>FixedVersion</c> does not mean no fix exists, since the NuGet feed never states one.
/// </summary>
public sealed record SecurityAdvisory(
    string Id,
    string Severity,
    double? CvssScore,
    string Summary,
    string FixedVersion,
    string Url);
