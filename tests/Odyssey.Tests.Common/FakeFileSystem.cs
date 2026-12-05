using Odyssey.Abstractions.Discovery;

namespace Odyssey.Tests.Common;

/// <summary>
/// An in-memory <see cref="IFileSystem"/> over a path-to-content map. It counts reads, and can make a
/// file exist but fail to open, like a permission-denied file or one removed mid-walk.
/// </summary>
/// <remarks>Only a leading <c>./</c> is stripped, never every leading dot, or <c>.npmrc</c> would go missing.</remarks>
public sealed class FakeFileSystem(
    IReadOnlyDictionary<string, string> files,
    IReadOnlySet<string>? unreadable = null) : IFileSystem
{
    private readonly Dictionary<string, string> _files =
        files.ToDictionary(file => NormalizePath(file.Key), file => file.Value);

    private readonly HashSet<string> _unreadable =
        [.. unreadable?.Select(NormalizePath) ?? []];

    public int Reads { get; private set; }

    public bool FileExists(string path) => _files.ContainsKey(NormalizePath(path));

    public string ReadAllText(string path)
    {
        var normalized = NormalizePath(path);

        if (_unreadable.Contains(normalized))
            throw new IOException($"Access to '{normalized}' is denied.");

        var content = _files[normalized];
        Reads++;
        return content;
    }

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("./", StringComparison.Ordinal) ? normalized[2..] : normalized;
    }
}
