using System.Collections.Concurrent;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>Gives each version the notes <paramref name="answer"/> returns, and records the versions asked about.</summary>
public sealed class FakeVersionEnricher(Func<string, Task<string>> answer) : IVersionEnricher
{
    private readonly ConcurrentQueue<string> _asked = new();

    public IReadOnlyList<string> Asked => [.. _asked];

    public async Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source, string version, DateTime? releasedAt, CancellationToken cancellationToken)
    {
        _asked.Enqueue(version);
        return new VersionEnrichment(ScanSourceType.Changelog, await answer(version));
    }
}
