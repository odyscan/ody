using System.Collections.Concurrent;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Tests.Common;

/// <summary>
/// An in-memory <see cref="IDiscoveryFileProvider"/> keyed by repository-relative path. It counts reads
/// per file, so a test can assert a shared file is read once. Reading <c>unreadableFile</c> throws.
/// </summary>
public sealed class FakeDiscoveryFileProvider(
    IReadOnlyDictionary<string, string> files,
    string? unreadableFile = null) : IDiscoveryFileProvider
{
    private readonly ConcurrentDictionary<string, int> _readCounts = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, int> ReadCounts => _readCounts;

    public Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>([.. files.Keys]);

    public Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default)
    {
        _readCounts.AddOrUpdate(fileKey, 1, (_, n) => n + 1);
        if (fileKey == unreadableFile)
            throw new IOException($"Can't read '{fileKey}'.");

        return Task.FromResult(files.TryGetValue(fileKey, out var content) ? content : string.Empty);
    }

    public string GetRelativePath(string fileKey) => fileKey;
}
