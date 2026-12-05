namespace Odyssey.Abstractions.Scanner;

/// <summary>Data an <see cref="ITransitionEnricher"/> needs that the transition does not carry.</summary>
public interface ITransitionContext
{
    /// <summary>The metadata JSON of a transition's from-version, or <c>null</c> when there is none.</summary>
    Task<string?> GetFromVersionMetadataAsync(Guid fromVersionId, CancellationToken ct);
}
