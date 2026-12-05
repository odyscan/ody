using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>A store whose persist always fails, by default with the conflict of a lost write race.</summary>
internal sealed class ConflictingScanStore(Exception? failure = null) : InMemoryScanStore
{
    private readonly Exception _failure =
        failure ?? new ScanStorageConflictException("a concurrent scan got there first");

    public override Task PersistVersionsAndTransitionsAsync(
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken ct) => Task.FromException(_failure);
}
