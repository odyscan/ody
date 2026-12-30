namespace Odyssey.Abstractions;

/// <summary>Size limits on stored version text.</summary>
public static class VersionBounds
{
    /// <summary>
    /// Longest version a scan records; a longer one is skipped whole. It is the longest npm's own parser accepts.
    /// Stored column widths match it.
    /// </summary>
    public const int MaxVersionLength = 256;

    /// <summary>
    /// Longest release notes kept for a version; the rest is dropped. A stored column width matches it, so
    /// change both together.
    /// </summary>
    public const int MaxReleaseNotesLength = 20_000;

    /// <summary>
    /// Longest release-notes link kept; a longer one is dropped whole. A stored column width matches it.
    /// </summary>
    public const int MaxReleaseNotesUrlLength = 2048;
}
