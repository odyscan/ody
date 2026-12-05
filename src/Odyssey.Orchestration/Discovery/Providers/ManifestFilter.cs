using System.Collections.Frozen;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Discovery.Providers;

/// <summary>
/// The union of every ecosystem's manifest patterns, so one walk of the repository finds only files a
/// discoverer might claim. Each <see cref="IProjectFileDiscoverer.CanHandle"/> still makes the final call.
/// </summary>
public sealed class ManifestFilter
{
    private static readonly FrozenSet<string> SkipDirs = new[]
    {
        "node_modules", "bin", "obj", "dist", ".git", ".vs",
        "migrations", "__pycache__", "__generated__",
        "fhir-packages", "npm-cache"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _fileNames;
    private readonly HashSet<string> _extensions;
    private readonly HashSet<string> _fileNamePrefixes;

    private ManifestFilter(
        HashSet<string> fileNames,
        HashSet<string> extensions,
        HashSet<string> fileNamePrefixes,
        HashSet<string> allowedDotDirectories)
    {
        _fileNames = fileNames;
        _extensions = extensions;
        _fileNamePrefixes = fileNamePrefixes;
        AllowedDotDirectories = allowedDotDirectories;
    }

    /// <summary>Dot-prefixed directories to walk even though dot folders are skipped by default.</summary>
    internal IReadOnlySet<string> AllowedDotDirectories { get; }

    internal bool IsEmpty => _fileNames.Count == 0 && _extensions.Count == 0 && _fileNamePrefixes.Count == 0;

    /// <summary>
    /// The files <paramref name="discoverers"/> claim, plus what <paramref name="providers"/> add for files no
    /// discoverer parses.
    /// </summary>
    public static ManifestFilter From(
        IEnumerable<IManifestPatternProvider> providers, IEnumerable<IProjectFileDiscoverer> discoverers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(discoverers);

        var providerList = providers.ToList();
        var discovererList = discoverers.ToList();

        return new ManifestFilter(
            IgnoringCase(providerList.SelectMany(p => p.ExactFileNames).Concat(discovererList.SelectMany(d => d.FileNames))),
            IgnoringCase(providerList.SelectMany(p => p.Extensions).Concat(discovererList.SelectMany(d => d.Extensions))),
            IgnoringCase(providerList.SelectMany(p => p.FileNamePrefixes)),
            IgnoringCase(providerList.SelectMany(p => p.AllowedDotDirectories)
                .Concat(discovererList.SelectMany(d => d.AllowedDotDirectories))));
    }

    private static HashSet<string> IgnoringCase(IEnumerable<string> values) =>
        new(values, StringComparer.OrdinalIgnoreCase);

    public bool IsManifest(string fileName)
    {
        if (_fileNames.Contains(fileName))
        {
            return true;
        }

        var extension = Path.GetExtension(fileName);
        if (!string.IsNullOrEmpty(extension) && _extensions.Contains(extension))
        {
            return true;
        }

        foreach (var prefix in _fileNamePrefixes)
        {
            if (fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Skips build output, caches and VCS folders, and every dot folder not in
    /// <see cref="AllowedDotDirectories"/>. Every provider uses this, so a repository gives the same files
    /// whatever its source.
    /// </summary>
    public bool ShouldTraverse(string directoryName)
    {
        if (SkipDirs.Contains(directoryName))
        {
            return false;
        }

        if (directoryName.Length > 0 && directoryName[0] == '.')
        {
            return AllowedDotDirectories.Contains(directoryName);
        }

        return true;
    }
}
