using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;

namespace Odyssey.OpenCli.Advisories;

/// <summary>
/// Which packages may be checked against OSV, and their stored result. Only a version from a public feed in an
/// OSV-indexed ecosystem is checked: a private feed's package names must never reach OSV.
/// </summary>
internal sealed class OsvAdvisoryGate(ISecurityAdvisoryProvider provider, Ecosystems ecosystems)
{
    public bool IsOsvIndexed(string ecosystem) => ecosystems.IsOsvIndexed(ecosystem);

    public bool IsEligible(string ecosystem, string? version, string feedUrl) =>
        !string.IsNullOrWhiteSpace(version) && ecosystems.IsOsvEligible(ecosystem, feedUrl);

    /// <inheritdoc cref="Ecosystems.OsvName"/>
    public string OsvName(string ecosystem) => ecosystems.OsvName(ecosystem);

    public Task<AdvisoryLookup> LookupAsync(
        string ecosystem, string identifier, string version, CancellationToken cancellationToken) =>
        provider.GetAdvisoriesAsync(ecosystem, identifier, version, integrationId: null, cancellationToken);
}
