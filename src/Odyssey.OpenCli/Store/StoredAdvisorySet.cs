using Odyssey.Abstractions.Advisories;

namespace Odyssey.OpenCli.Store;

/// <summary>The stored advisory state of one package version.</summary>
/// <param name="CheckedAt">When the lookup that produced <paramref name="Advisories"/> completed (UTC).</param>
/// <param name="Advisories">The advisories affecting the version; empty when it is clean.</param>
/// <param name="Stale">
/// True when the last advisory pass did not refresh this row, as in an OSV outage. It reports as not checked.
/// </param>
internal sealed record StoredAdvisorySet(DateTime CheckedAt, IReadOnlyList<SecurityAdvisory> Advisories, bool Stale);
