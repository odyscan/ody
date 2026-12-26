using System.Collections.Concurrent;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>
/// Gives each version the notes <paramref name="answer"/> returns, or none when they are empty, and records the
/// versions asked about.
/// </summary>
public sealed class FakeVersionEnricher(Func<string, Task<string>> answer) : IVersionEnricher
{
    private readonly ConcurrentQueue<string> _asked = new();

    public IReadOnlyList<string> Asked => [.. _asked];

    public async Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source, string version, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        _asked.Enqueue(version);
        var notes = await answer(version);
        return notes.Length == 0 ? null : new VersionEnrichment(ScanSourceType.Changelog, notes);
    }
}
