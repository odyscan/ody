using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>An in-memory scan store that keeps every restatement written to it.</summary>
public sealed class RecordingScanStore : InMemoryScanStore
{
    public List<VersionRestatement> RestatementsWritten { get; } = [];

    public override Task ApplyRestatementsAsync(
        Guid integrationId,
        IReadOnlyList<VersionRestatement> restatements,
        CancellationToken ct)
    {
        RestatementsWritten.AddRange(restatements);
        return base.ApplyRestatementsAsync(integrationId, restatements, ct);
    }
}
