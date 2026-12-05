using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using static Odyssey.Npm.Discovery.NpmConfigPrimitives;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Reads the registry routing (<c>registry=</c> and <c>@scope:registry=</c>) from every <c>.npmrc</c> from a
/// repository root upward, then the user-level <c>~/.npmrc</c>. Like npm, a nearer file wins per key. Other
/// settings are ignored and <c>${VAR}</c> values are left as written.
/// </summary>
public sealed class NpmConfigReader(
    IFileSystem fileSystem,
    ILogger<NpmConfigReader> logger,
    string? userConfigDirectory = null)
{
    private readonly string? _userConfigDirectory = DefaultUserConfigDirectory(userConfigDirectory);

    /// <summary>
    /// Merges every <c>.npmrc</c> from <paramref name="repoRoot"/> upward, then <c>~/.npmrc</c>. An unreadable
    /// file is logged and skipped, so it cannot drop a nearer file's private scope and send that scope to the
    /// public registry. With no config, the map routes everything to the public registry.
    /// </summary>
    public NpmSourceMap ReadSources(string repoRoot)
    {
        var paths = fileSystem.EnumerateConfigPathsUpward(repoRoot, ConfigFileNames)
            .Concat(fileSystem.UserNpmrcPaths(_userConfigDirectory));
        var (contents, readFailed) = ReadResilient(paths);
        return MergeConfigs(contents, readFailed);
    }

    private (List<string> Contents, bool ReadFailed) ReadResilient(IEnumerable<string> paths)
    {
        var contents = new List<string>();
        var readFailed = false;
        foreach (var path in paths)
        {
            try
            {
                contents.Add(fileSystem.ReadAllText(path));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to read .npmrc '{Path}'; skipping it.", path);
                readFailed = true;
            }
        }

        return (contents, readFailed);
    }

    private static NpmSourceMap MergeConfigs(IEnumerable<string> configContents, bool readFailed)
    {
        string? defaultRegistry = null;
        var scopedRegistries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var content in configContents)
        {
            foreach (var (key, value) in ParseRegistryEntries(content))
            {
                if (key == DefaultRegistryKey)
                    defaultRegistry ??= value;
                else
                    scopedRegistries.TryAdd(key, value);
            }
        }

        return new NpmSourceMap
        {
            DefaultRegistry = defaultRegistry ?? NpmEcosystem.DefaultRegistryUrl,
            ScopedRegistries = scopedRegistries,
            ReadFailed = readFailed,
        };
    }

    private static IEnumerable<(string Key, string Value)> ParseRegistryEntries(string content)
    {
        foreach (var (key, value) in content.EnumerateNpmrcEntries())
        {
            if (value.Length == 0 || !key.IsRegistryDeclaration())
                continue;

            if (key.Equals(DefaultRegistryKey, StringComparison.OrdinalIgnoreCase))
            {
                yield return (DefaultRegistryKey, value);
                continue;
            }

            var scope = key[..^ScopedRegistrySuffix.Length].ToLowerInvariant();
            if (scope.Length > 1)
                yield return (scope, value);
        }
    }
}
