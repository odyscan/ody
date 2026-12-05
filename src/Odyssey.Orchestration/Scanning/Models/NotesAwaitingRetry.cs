using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>A stored version whose notes a scan retries.</summary>
/// <param name="VersionId">The stored version's identifier.</param>
/// <param name="Kind">The kind of the notes it holds, or <c>null</c> when it holds none.</param>
/// <param name="ReleasedAt">Its stored release date (UTC), or <c>null</c> when the registry gave none.</param>
public sealed record NotesAwaitingRetry(Guid VersionId, EnrichmentKind? Kind, DateTime? ReleasedAt)
{
    /// <summary>Whether <paramref name="notes"/> beat the stored ones: any notes for none, a higher kind for weak ones.</summary>
    /// <remarks>The stores rank stored notes the same way; change them together.</remarks>
    internal bool IsImprovedBy(VersionEnrichment notes) => Kind is null || notes.Kind > Kind;
}
