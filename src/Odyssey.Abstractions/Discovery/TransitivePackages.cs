namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Finds the <see cref="TransitivePackage"/>s: every version the lock files resolve or the manifests declare, less
/// the ones the integrations resolve to.
/// </summary>
public static class TransitivePackages
{
    /// <summary>The versions no integration covers, ordered by ecosystem, identifier and version.</summary>
    /// <remarks>
    /// A declared minimum version is left out when the lock file beside its project resolves the package, since the
    /// lock says what really runs there. A shared props file needs that of every project below that takes its
    /// version. An exact pin always counts.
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

        var covered = integrations
            .Where(i => !string.IsNullOrEmpty(i.ResolvedVersion))
            .Select(i => new PackageVersion(i.Ecosystem, i.Identifier, i.ResolvedVersion!, identifierComparer))
            .ToHashSet();

        var versionlessByIdentifier = declarations
            .Where(d => string.IsNullOrEmpty(d.Version))
            .ToLookup(d => d.Identifier, d => d.SourceFilePath, identifierComparer);
        var lockFilesByIdentifier = snapshots.ToLookup(s => s.Identifier, s => s.SourceFilePath, identifierComparer);

        return snapshots
            .Concat(declarations.Where(d => d.IsFrozen || !IsLocked(d, versionlessByIdentifier, lockFilesByIdentifier)))
            .Where(s => !string.IsNullOrEmpty(s.Identifier) && !string.IsNullOrEmpty(s.Version))
            .GroupBy(s => new PackageVersion(s.Ecosystem, s.Identifier, s.Version!, identifierComparer))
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
        var folder = ManifestPath.Folder(declaration.SourceFilePath);
        var lockFolders = lockFilesByIdentifier[declaration.Identifier].Select(ManifestPath.Folder).ToHashSet(StringComparer.Ordinal);
        if (!ManifestPath.IsSharedBySubfolders(declaration.SourceFilePath))
        {
            return lockFolders.Contains(folder);
        }

        var projectsBelow = versionlessByIdentifier[declaration.Identifier]
            .Where(path => !ManifestPath.IsSharedBySubfolders(path) && path.StartsWith(folder, StringComparison.Ordinal));
        return lockFolders.Any(lockFolder => lockFolder.StartsWith(folder, StringComparison.Ordinal))
            && projectsBelow.All(path => lockFolders.Contains(ManifestPath.Folder(path)));
    }
}
