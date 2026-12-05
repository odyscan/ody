using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Adds ecosystem-specific signals to a new <see cref="VersionTransition"/>. The scan pipeline runs every
/// registered enricher on every new transition.
/// </summary>
public interface ITransitionEnricher
{
    /// <summary>
    /// Reads the to-version's metadata, <paramref name="deltaMetadata"/> (<c>null</c> when it has none), and updates
    /// the transition's metadata or breaking-change flag in place.
    /// </summary>
    Task EnrichAsync(
        VersionTransition transition,
        JsonObject? deltaMetadata,
        ITransitionContext context,
        CancellationToken ct);
}
