using Odyssey.Abstractions.Scanner;

namespace Odyssey.Tests.Common;

/// <summary>Answers <see cref="Result"/>, or throws <see cref="Throw"/> when it is set.</summary>
public sealed class FakeEnrichmentProber : IEnrichmentSourceProber
{
    public IReadOnlyList<DiscoveredEnrichmentSource> Result { get; set; } = [];

    public Exception? Throw { get; set; }

    public Task<IReadOnlyList<DiscoveredEnrichmentSource>> ProbeAsync(
        EnrichmentHint hint, CancellationToken cancellationToken = default)
    {
        if (Throw is not null)
            throw Throw;

        return Task.FromResult(Result);
    }
}
