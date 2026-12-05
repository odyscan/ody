using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// The line between the scanned repository's config and the user's own: the enclosing checkout, not the
/// directory the scan started in, so scanning a subfolder cannot put committed config on the trusted side.
/// A scan under no checkout has no line, and fails closed.
/// </summary>
public sealed class RepositoryTrustRoot
{
    private const string GitMarker = ".git";

    private RepositoryTrustRoot(string root, bool isAnchored)
    {
        Root = root;
        IsAnchored = isAnchored;
    }

    /// <summary>The directory config provenance is measured against.</summary>
    public string Root { get; }

    /// <summary>
    /// Whether a <c>.git</c> marker anchored <see cref="Root"/>. When false, the tree's parent folders are no
    /// more the user's than the tree itself.
    /// </summary>
    internal bool IsAnchored { get; }

    /// <summary>
    /// Anchors on the outermost folder at or above <paramref name="scanPath"/> with a <c>.git</c> marker, or none.
    /// Outermost, because a submodule or worktree also has a <c>.git</c> file. <paramref name="markerExists"/> is for
    /// tests; the default accepts a file or a directory.
    /// </summary>
    public static RepositoryTrustRoot Resolve(string scanPath, Func<string, bool>? markerExists = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scanPath);

        var exists = markerExists ?? (path => Directory.Exists(path) || File.Exists(path));
        var full = Path.GetFullPath(scanPath);

        string? outermost = null;
        for (var current = new DirectoryInfo(full); current is not null; current = current.Parent)
        {
            if (exists(Path.Combine(current.FullName, GitMarker)))
            {
                outermost = current.FullName;
            }
        }

        return outermost is null
            ? new RepositoryTrustRoot(full, isAnchored: false)
            : new RepositoryTrustRoot(outermost, isAnchored: true);
    }

    /// <summary>
    /// A boundary at <paramref name="root"/>, for a caller that already knows its checkout. Prefer
    /// <see cref="Resolve"/>: passing the scan path here reopens the subfolder hole.
    /// </summary>
    internal static RepositoryTrustRoot AnchoredAt(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        return new RepositoryTrustRoot(root, isAnchored: true);
    }

    /// <summary>
    /// Whether <paramref name="configPath"/> counts as the repository's: the untrusted side, which may route a feed but
    /// never vouch for a credentialed host. A user-level config (<paramref name="fromUserConfigLayer"/>) is trusted
    /// even unanchored; without an anchor every other walked config is the repository's.
    /// </summary>
    internal bool IsRepositoryOwned(string configPath, bool fromUserConfigLayer, ILogger? logger = null) =>
        (!IsAnchored && !fromUserConfigLayer) || configPath.IsInsideRepository(Root, logger);
}
