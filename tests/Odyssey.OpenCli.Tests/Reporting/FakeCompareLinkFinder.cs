using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>Answers every upgrade with <see cref="Link"/>, and records what it was asked.</summary>
internal sealed class FakeCompareLinkFinder : ICompareLinkFinder
{
    public CompareLink Link { get; set; } = CompareLink.None;

    public List<(string From, string To)> Asked { get; } = [];

    public Task<CompareLink> FindAsync(
        IReadOnlyList<ConfiguredSource> sources, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        Asked.Add((fromVersion, toVersion));
        return Task.FromResult(Link);
    }
}
