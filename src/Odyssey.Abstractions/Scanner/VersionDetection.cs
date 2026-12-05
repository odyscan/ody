namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// What one detector found. <paramref name="Enumerated"/> is true when <paramref name="Versions"/> is the source's
/// complete list, so a missing version is gone from the registry; false when the detector cannot tell an empty
/// registry from a failed question, such as npm's 404. Set per call, not per detector.
/// </summary>
public sealed record VersionDetection(IReadOnlyList<VersionInfo> Versions, bool Enumerated)
{
    /// <summary>Nothing found, and nothing to conclude from that.</summary>
    public static readonly VersionDetection None = new([], Enumerated: false);

    /// <summary>
    /// What the detector wants back as <see cref="ScanContext.DetectorState"/> next scan, such as a content
    /// hash. Saved once the versions commit; empty keeps the stored state. Keep it a small JSON document,
    /// since it is loaded on every scan of the source.
    /// </summary>
    public string DetectorState { get; init; } = string.Empty;
}
