namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// A move from one version to another in the scan pipeline. Transition enrichers set
/// <see cref="HasBreakingChanges"/> and <see cref="Metadata"/>.
/// </summary>
public sealed class VersionTransition
{
    public required Guid Id { get; init; }

    public required Guid FromVersionId { get; init; }

    public required Guid ToVersionId { get; init; }

    public bool HasBreakingChanges { get; set; }

    public string? Metadata { get; set; }
}
