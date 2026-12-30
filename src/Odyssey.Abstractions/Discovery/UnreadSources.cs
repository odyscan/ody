namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// What a discover could not read: the ecosystems with a failed lock file, and the repository-relative failed
/// manifests. Neither is evidence that a version stored before went away.
/// </summary>
public sealed record UnreadSources(IReadOnlyList<string> LockEcosystems, IReadOnlyList<string> Manifests)
{
    public static UnreadSources None { get; } = new([], []);

    /// <summary>
    /// <paramref name="found"/>, which holds each version once, then the <paramref name="stored"/> versions in this
    /// discover's scope that an unread file may still name, with only those files. A version in both has the files
    /// of both. An ecosystem with a failed lock file keeps every file, as the failed one isn't known.
    /// </summary>
    public IReadOnlyList<TransitivePackage> MergeStored(
        IReadOnlyList<TransitivePackage> found,
        IReadOnlyList<TransitivePackage> stored,
        Func<string, StringComparer> identifierComparer)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(stored);
        if (LockEcosystems.Count == 0 && Manifests.Count == 0)
        {
            return found;
        }

        var kept = stored.Select(WithFilesThatMayStillNameIt()).Where(p => p.Files.Count > 0);
        return
        [
            .. found.Concat(kept)
                .GroupBy(p => (p.Ecosystem, p.Identifier, p.Version), TransitivePackages.KeyComparer(identifierComparer))
                .Select(same => same.First() with
                {
                    Files = [.. same.SelectMany(p => p.Files).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                }),
        ];
    }

    private Func<TransitivePackage, TransitivePackage> WithFilesThatMayStillNameIt()
    {
        var lockEcosystems = LockEcosystems.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var manifests = Manifests.ToHashSet(StringComparer.Ordinal);
        var sharedFolders = Manifests.Where(ManifestPath.IsSharedBySubfolders).Select(ManifestPath.Folder)
            .ToHashSet(StringComparer.Ordinal);

        return package => lockEcosystems.Contains(package.Ecosystem)
            ? package
            : package with { Files = [.. package.Files.Where(MayStillDeclare)] };

        bool MayStillDeclare(string file) =>
            manifests.Contains(file)
            || (ManifestPath.IsMsBuild(file) && ManifestPath.FoldersAbove(file).Any(sharedFolders.Contains));
    }
}
