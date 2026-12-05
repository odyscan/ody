using Odyssey.Abstractions.Advisories;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// One package version's advisory result for <see cref="AdvisoryStore.UpsertSetsAsync"/>.
/// <paramref name="Advisories"/> is empty when it is clean.
/// </summary>
internal sealed record AdvisorySetRecord(
    string Ecosystem,
    string Identifier,
    string Version,
    IReadOnlyList<SecurityAdvisory> Advisories);
