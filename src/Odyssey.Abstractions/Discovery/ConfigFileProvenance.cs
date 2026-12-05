using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Tells whether a config file found by <see cref="ConfigFileWalk"/> belongs to the scanned repository or
/// to the user, such as their own <c>~/.npmrc</c>. Credential trust turns on this.
/// </summary>
public static class ConfigFileProvenance
{
    private const StringComparison PathComparison = StringComparison.OrdinalIgnoreCase;

    extension(string configPath)
    {
        /// <summary>
        /// Whether this path is at or under <paramref name="repositoryRoot"/>. A path that cannot be
        /// resolved counts as inside, because outside is the trusted side.
        /// </summary>
        public bool IsInsideRepository(string repositoryRoot, ILogger? logger = null)
        {
            if (string.IsNullOrEmpty(repositoryRoot))
            {
                return true;
            }

            try
            {
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryRoot));
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configPath));

                return full.Equals(root, PathComparison)
                    || full.StartsWith(root + Path.DirectorySeparatorChar, PathComparison);
            }
            catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
            {
                logger?.LogWarning(
                    ex, "Could not resolve config path '{Path}' under repository root '{Root}'; "
                      + "treating it as inside the repository.",
                    configPath, repositoryRoot);
                return true;
            }
        }
    }
}
