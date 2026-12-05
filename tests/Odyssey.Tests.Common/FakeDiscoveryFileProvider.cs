using System.Collections.Concurrent;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Tests.Common;

/// <summary>
/// An in-memory <see cref="IDiscoveryFileProvider"/> keyed by repository-relative path. It counts reads
/// per file, so a test can assert a shared file is read once.
/// </summary>
public sealed class FakeDiscoveryFileProvider(IReadOnlyDictionary<string, string> files) : IDiscoveryFileProvider
{
    private readonly ConcurrentDictionary<string, int> _readCounts = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, int> ReadCounts => _readCounts;

    public Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>([.. files.Keys]);

    public Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default)
    {
        _readCounts.AddOrUpdate(fileKey, 1, (_, n) => n + 1);
        return Task.FromResult(files.TryGetValue(fileKey, out var content) ? content : string.Empty);
    }

    public string GetRelativePath(string fileKey) => fileKey;
}
