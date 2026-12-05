using System.Collections.Concurrent;
using System.Security;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Orchestration.Discovery.Providers;

/// <summary>Walks a local repository once for manifest files, and reads a file two ecosystems claim only once.</summary>
/// <remarks>
/// Each read is capped at <see cref="ManifestBounds.MaxBytes"/> so a huge manifest cannot exhaust memory
/// before a parser sees it. Nesting depth is capped separately, in the parsers.
/// </remarks>
public sealed class LocalDiscoveryFileProvider(
    string root,
    ManifestFilter filter,
    ILogger<LocalDiscoveryFileProvider> logger,
    int maxBytes = ManifestBounds.MaxBytes,
    long maxCachedBytes = LocalDiscoveryFileProvider.DefaultMaxCachedBytes) : IDiscoveryFileProvider
{
    /// <summary>
    /// Most content the cache keeps, so many large manifests cannot add up to the same memory problem. Past
    /// it, reads still work but are not cached. No eviction: each manifest is read only once or twice.
    /// </summary>
    internal const long DefaultMaxCachedBytes = 64 * 1024 * 1024;

    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _contentCache = new(StringComparer.Ordinal);
    private long _cachedBytes;

    public Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default)
        => Task.FromResult(EnumerateManifests(ct));

    public Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (Interlocked.Read(ref _cachedBytes) >= maxCachedBytes)
        {
            return ReadBoundedAsync(fileKey, ct);
        }

        return _contentCache.GetOrAdd(fileKey, key => new Lazy<Task<string>>(() => ReadEvictingOnFaultAsync(key))).Value;
    }

    private async Task<string> ReadEvictingOnFaultAsync(string fileKey)
    {
        try
        {
            var content = await ReadBoundedAsync(fileKey, CancellationToken.None);

            Interlocked.Add(ref _cachedBytes, (long)content.Length * sizeof(char));
            return content;
        }
        catch
        {
            _contentCache.TryRemove(fileKey, out _);
            throw;
        }
    }

    private Task<string> ReadBoundedAsync(string fileKey, CancellationToken ct)
        => BoundedFileRead.ReadAllTextAsync(ToAbsolute(fileKey), maxBytes, ct);

    public string GetRelativePath(string fileKey)
    {
        if (!Path.IsPathRooted(fileKey))
        {
            return fileKey;
        }

        try { return Path.GetRelativePath(root, fileKey); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not make a relative path for discovery file {FileKey}; using the original key.", fileKey);
            return fileKey;
        }
    }

    private string ToAbsolute(string fileKey)
        => Path.IsPathRooted(fileKey) ? fileKey : Path.GetFullPath(fileKey, root);

    private IReadOnlyList<string> EnumerateManifests(CancellationToken ct)
    {
        if (filter.IsEmpty)
        {
            return [];
        }

        if (!Directory.Exists(root))
        {
            logger.LogWarning("Repository root '{Root}' does not exist; discovery found no files.", root);
            return [];
        }

        var rootFull = Path.GetFullPath(root);
        var results = new List<string>();
        Walk(new DirectoryInfo(rootFull), rootFull, results, ct);
        results.Sort(StringComparer.Ordinal);
        return results;
    }

    private void Walk(DirectoryInfo start, string rootFull, List<string> results, CancellationToken ct)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(start);

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();

            var directory = pending.Pop();

            if (TryList(directory.GetFiles, directory.FullName, "files") is not { } files)
                continue;

            results.AddRange(files
                .Where(file => filter.IsManifest(file.Name) && !IsReparsePoint(file))
                .Select(file => Path.GetRelativePath(rootFull, file.FullName).Replace('\\', '/')));

            if (TryList(directory.GetDirectories, directory.FullName, "sub-directories") is not { } subs)
                continue;

            foreach (var sub in subs.Where(sub => !IsReparsePoint(sub) && filter.ShouldTraverse(sub.Name)))
            {
                pending.Push(sub);
            }
        }
    }

    /// <summary>Whether <paramref name="entry"/> is a symlink or junction; logs and counts the skip.</summary>
    /// <remarks>
    /// A warning, not debug: real repositories have none, and a manifest linked to a credential file is
    /// an attack worth seeing in default logs.
    /// </remarks>
    private bool IsReparsePoint(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        logger.LogWarning("Skipping link '{Path}' (a reparse point): discovery does not follow links that could leave the repository.", entry.FullName);
        OdysseyMetrics.DocumentRefusals.Add(
            1,
            new KeyValuePair<string, object?>("document", "manifest"),
            new KeyValuePair<string, object?>("reason", "reparse_point"));
        return true;
    }

    /// <summary>
    /// The entries <paramref name="list"/> returns, or <see langword="null"/> after a warning when the
    /// directory cannot be read. An invalid path counts as unreadable.
    /// </summary>
    private T[]? TryList<T>(Func<T[]> list, string directory, string subject)
    {
        try
        {
            return list();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or ArgumentException)
        {
            logger.LogWarning(ex, "Could not list {Subject} under '{Directory}'; skipping them.", subject, directory);
            return null;
        }
    }
}
