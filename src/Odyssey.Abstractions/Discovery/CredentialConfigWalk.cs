using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Reads every config file on the upward walk, then the user-level ones, and tags each as the repository's or
/// not. Parsing stays with each ecosystem's reader; <c>build</c> gets the files nearest first.
/// </summary>
public sealed class CredentialConfigWalk<TConfig>(
    IFileSystem fileSystem,
    IReadOnlyList<string> fileNames,
    Func<IEnumerable<string>> userLayerPaths,
    Func<IReadOnlyList<CredentialConfigFile>, TConfig> build,
    ILogger logger)
{
    private readonly IFileSystem _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    private readonly IReadOnlyList<string> _fileNames = fileNames ?? throw new ArgumentNullException(nameof(fileNames));

    private readonly Func<IEnumerable<string>> _userLayerPaths =
        userLayerPaths ?? throw new ArgumentNullException(nameof(userLayerPaths));

    private readonly Func<IReadOnlyList<CredentialConfigFile>, TConfig> _build =
        build ?? throw new ArgumentNullException(nameof(build));

    private readonly ConcurrentDictionary<(string StartDirectory, string Root, bool IsAnchored), Lazy<TConfig>>
        _cache = new();

    /// <summary>The config built from the files reachable from <paramref name="startDirectory"/>.</summary>
    internal TConfig Collect(string startDirectory, RepositoryTrustRoot trustRoot)
    {
        ArgumentNullException.ThrowIfNull(startDirectory);
        ArgumentNullException.ThrowIfNull(trustRoot);

        var key = (startDirectory, trustRoot.Root, trustRoot.IsAnchored);
        var lazy = _cache.GetOrAdd(key, _ => new Lazy<TConfig>(() => _build(ReadFiles(startDirectory, trustRoot))));

        try
        {
            return lazy.Value;
        }
        catch
        {
            _cache.TryRemove(new KeyValuePair<(string, string, bool), Lazy<TConfig>>(key, lazy));
            throw;
        }
    }

    private List<CredentialConfigFile> ReadFiles(string startDirectory, RepositoryTrustRoot trustRoot)
    {
        var paths = _fileSystem
            .EnumerateConfigPathsUpward(startDirectory, _fileNames)
            .Select(path => (Path: path, FromUserConfigLayer: false))
            .Concat(_userLayerPaths().Select(path => (Path: path, FromUserConfigLayer: true)));

        var files = new List<CredentialConfigFile>();
        foreach (var (path, fromUserConfigLayer) in paths)
        {
            string content;
            try
            {
                content = _fileSystem.ReadAllText(path);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to read config file '{Path}'; skipping it.", path);
                continue;
            }

            files.Add(new CredentialConfigFile(
                path, content, trustRoot.IsRepositoryOwned(path, fromUserConfigLayer, logger)));
        }

        return files;
    }
}
