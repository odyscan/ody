using Odyssey.Abstractions.Advisories;
using Odyssey.Orchestration.Advisories;

namespace Odyssey.OpenCli.Tests.Advisories.Fakes;

/// <summary>Returns a fixed list of lookups and records the last queries.</summary>
internal sealed class StubOsvAdvisoryClient(IReadOnlyList<AdvisoryLookup>? results = null) : IOsvAdvisoryClient
{
    private readonly IReadOnlyList<AdvisoryLookup> _results = results ?? [];

    public IReadOnlyList<OsvAdvisoryQuery>? LastQueries { get; private set; }

    public Task<IReadOnlyList<AdvisoryLookup>> QueryAsync(
        IReadOnlyList<OsvAdvisoryQuery> queries, CancellationToken cancellationToken)
    {
        LastQueries = queries;
        return Task.FromResult(_results);
    }
}
