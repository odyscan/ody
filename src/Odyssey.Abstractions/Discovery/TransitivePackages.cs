using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Finds the <see cref="TransitivePackage"/>s: every version the lock files resolve or the manifests declare, less
/// the ones the integrations resolve to.
/// </summary>
public static class TransitivePackages
{
    /// <summary>
    /// Compares <c>(ecosystem, identifier, version)</c>: identifiers with the ecosystem's
    /// <paramref name="identifierComparer"/>, the rest ignoring case.
    /// </summary>
    public static IEqualityComparer<(string Ecosystem, string Identifier, string Version)> KeyComparer(
        Func<string, StringComparer> identifierComparer) => new PackageVersionComparer(identifierComparer);

    /// <summary>
    /// Whether a manifest in <paramref name="unread"/> may still declare a version stored with <paramref name="files"/>:
    /// it is one of them, or a shared props file above one, which may hold the version.
    /// </summary>
    public static bool MayStillBeDeclared(IReadOnlyList<string> files, IReadOnlyList<string> unread) =>
        files.Where(file => !TransitiveFix.IsLockFile(file)).Any(file => unread.Any(manifest =>
            manifest == file
            || (IsSharedBySubfolders(manifest) && file.StartsWith(Folder(manifest), StringComparison.Ordinal))));

    /// <summary>The versions no integration covers, ordered by ecosystem, identifier and version.</summary>
    /// <remarks>
    /// A declared minimum version is left out when the lock file beside its project resolves the package, since the
    /// lock says what really runs there. A shared props file needs that of every project below that takes its version. An exact pin always counts.
    /// </remarks>
    internal static IReadOnlyList<TransitivePackage> Of(
        IReadOnlyList<ConsolidatedIntegration> integrations,
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        StringComparer identifierComparer)
    {
        ArgumentNullException.ThrowIfNull(integrations);
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(identifierComparer);

        var keyComparer = KeyComparer(_ => identifierComparer);
        var covered = integrations
            .Where(i => !string.IsNullOrEmpty(i.ResolvedVersion))
            .Select(i => (i.Ecosystem, i.Identifier, i.ResolvedVersion!))
            .ToHashSet(keyComparer);

        var versionlessByIdentifier = declarations
            .Where(d => string.IsNullOrEmpty(d.Version))
            .ToLookup(d => d.Identifier, d => d.SourceFilePath, identifierComparer);
        var lockFilesByIdentifier = snapshots.ToLookup(s => s.Identifier, s => s.SourceFilePath, identifierComparer);

        return snapshots
            .Concat(declarations.Where(d => d.IsFrozen || !IsLocked(d, versionlessByIdentifier, lockFilesByIdentifier)))
            .Where(s => !string.IsNullOrEmpty(s.Identifier) && !string.IsNullOrEmpty(s.Version))
            .GroupBy(s => (s.Ecosystem, s.Identifier, s.Version!), keyComparer)
            .Where(pair => !covered.Contains(pair.Key))
            .Select(pair => new TransitivePackage(
                pair.First().Ecosystem,
                pair.First().Identifier,
                pair.First().Version!,
                [.. pair.Select(s => s.SourceFilePath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]))
            .OrderBy(p => p.Ecosystem, StringComparer.Ordinal)
            .ThenBy(p => p.Identifier, StringComparer.Ordinal)
            .ThenBy(p => p.Version, StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsLocked(
        DiscoveredIntegration declaration,
        ILookup<string, string> versionlessByIdentifier,
        ILookup<string, string> lockFilesByIdentifier)
    {
        var folder = Folder(declaration.SourceFilePath);
        var lockFolders = lockFilesByIdentifier[declaration.Identifier].Select(Folder).ToHashSet(StringComparer.Ordinal);
        if (!IsSharedBySubfolders(declaration.SourceFilePath))
        {
            return lockFolders.Contains(folder);
        }

        var projectsBelow = versionlessByIdentifier[declaration.Identifier]
            .Where(path => !IsSharedBySubfolders(path) && path.StartsWith(folder, StringComparison.Ordinal));
        return lockFolders.Any(lockFolder => lockFolder.StartsWith(folder, StringComparison.Ordinal))
            && projectsBelow.All(path => lockFolders.Contains(Folder(path)));
    }

    private static bool IsSharedBySubfolders(string manifest) =>
        manifest.EndsWith(".props", StringComparison.OrdinalIgnoreCase);

    private static string Folder(string path) => path[..(path.LastIndexOfAny(['/', '\\']) + 1)];

    private sealed class PackageVersionComparer(Func<string, StringComparer> identifierComparer)
        : IEqualityComparer<(string Ecosystem, string Identifier, string Version)>
    {
        private static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;

        public bool Equals((string Ecosystem, string Identifier, string Version) x, (string Ecosystem, string Identifier, string Version) y) =>
            Ignore.Equals(x.Ecosystem, y.Ecosystem)
            && identifierComparer(x.Ecosystem).Equals(x.Identifier, y.Identifier)
            && Ignore.Equals(x.Version, y.Version);

        public int GetHashCode((string Ecosystem, string Identifier, string Version) key) =>
            HashCode.Combine(
                Ignore.GetHashCode(key.Ecosystem),
                identifierComparer(key.Ecosystem).GetHashCode(key.Identifier),
                Ignore.GetHashCode(key.Version));
    }
}
