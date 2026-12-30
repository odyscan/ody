using Odyssey.Abstractions.Discovery;

namespace Odyssey.Tests.Common;

/// <summary>
/// One ecosystem's discoverer with a fixed answer, by default nothing found. Records the files it was handed
/// and how often it ran.
/// </summary>
public sealed class FakeEcosystemDiscoverer(
    string ecosystem,
    IReadOnlyList<ConsolidatedIntegration>? result = null,
    IReadOnlyList<TransitivePackage>? transitive = null,
    bool hasLockFile = false,
    bool lockFileFailed = false,
    IReadOnlyList<string>? failedManifests = null,
    Action? onDiscover = null) : IEcosystemDiscoverer
{
    public int InvocationCount { get; private set; }

    public IReadOnlyList<string> ReceivedFiles { get; private set; } = [];

    public string Ecosystem => ecosystem;

    public Task<EcosystemDiscovery> DiscoverAsync(
        IReadOnlyList<string> fileKeys,
        IDiscoveryFileProvider provider,
        CancellationToken ct = default)
    {
        InvocationCount++;
        ReceivedFiles = fileKeys;
        onDiscover?.Invoke();
        return Task.FromResult(new EcosystemDiscovery(result ?? [], transitive ?? [], hasLockFile, lockFileFailed)
        {
            FailedManifests = failedManifests ?? [],
        });
    }
}
