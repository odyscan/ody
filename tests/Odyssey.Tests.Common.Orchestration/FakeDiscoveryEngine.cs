using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>A repository walk with a fixed answer, the integrations found or a failure. Records the request.</summary>
public sealed class FakeDiscoveryEngine : IDiscoveryEngine
{
    private readonly Func<Task<RepositoryDiscovery>> _answer;

    public FakeDiscoveryEngine(IReadOnlyList<ConsolidatedIntegration> result) =>
        _answer = () => Task.FromResult(new RepositoryDiscovery(result, [], []));

    public FakeDiscoveryEngine(RepositoryDiscovery result) =>
        _answer = () => Task.FromResult(result);

    /// <summary>Fails inside the task, as a real engine does, so a caller holding the task sees the same.</summary>
    public FakeDiscoveryEngine(Exception toThrow) =>
        _answer = () => Task.FromException<RepositoryDiscovery>(toThrow);

    public DiscoveryRequest? LastRequest { get; private set; }

    public Task<RepositoryDiscovery> DiscoverAsync(
        DiscoveryRequest request, CancellationToken ct = default)
    {
        LastRequest = request;
        return _answer();
    }
}
