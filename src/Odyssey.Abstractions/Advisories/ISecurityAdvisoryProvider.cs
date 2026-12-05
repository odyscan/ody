namespace Odyssey.Abstractions.Advisories;

/// <summary>Finds the security advisories that affect a package version.</summary>
/// <remarks>
/// Best-effort: a transient failure or an offline run must not throw out of a scan. It returns
/// <see cref="AdvisoryLookup.Unavailable"/> instead.
/// </remarks>
public interface ISecurityAdvisoryProvider
{
    /// <summary>
    /// The advisories affecting <paramref name="version"/> of the package. <paramref name="integrationId"/> is the
    /// host's own id for this package, or <c>null</c> when it has none. A provider that stores advisories can use it
    /// to tell apart two packages with the same ecosystem and identifier; a live lookup ignores it.
    /// </summary>
    Task<AdvisoryLookup> GetAdvisoriesAsync(
        string ecosystem,
        string identifier,
        string version,
        Guid? integrationId,
        CancellationToken cancellationToken);
}
