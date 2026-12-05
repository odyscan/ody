using Odyssey.Abstractions.Advisories;

namespace Odyssey.Orchestration.Advisories;

/// <summary>
/// Looks up security advisories on the public OSV API: one <c>POST /v1/querybatch</c> finds the affected
/// versions (ids only), then each distinct id is fetched once via <c>GET /v1/vulns/{id}</c> for detail.
/// A network failure gives a not-checked result instead of throwing.
/// </summary>
public interface IOsvAdvisoryClient
{
    /// <summary>
    /// Returns one <see cref="AdvisoryLookup"/> per query, in order. A failed batch gives
    /// <see cref="AdvisoryLookup.Unavailable"/>; a failed detail fetch keeps the finding with only its id and url.
    /// </summary>
    Task<IReadOnlyList<AdvisoryLookup>> QueryAsync(
        IReadOnlyList<OsvAdvisoryQuery> queries,
        CancellationToken cancellationToken);
}
