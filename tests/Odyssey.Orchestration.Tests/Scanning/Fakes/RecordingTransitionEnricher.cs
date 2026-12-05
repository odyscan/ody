using System.Text.Json.Nodes;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Tests.Scanning;

internal sealed class RecordingTransitionEnricher(Action<VersionTransition>? mutate = null) : ITransitionEnricher
{
    public List<VersionTransition> EnrichedTransitions { get; } = [];

    public Task EnrichAsync(
        VersionTransition transition,
        JsonObject? deltaMetadata,
        ITransitionContext context,
        CancellationToken ct)
    {
        EnrichedTransitions.Add(transition);
        mutate?.Invoke(transition);
        return Task.CompletedTask;
    }
}
