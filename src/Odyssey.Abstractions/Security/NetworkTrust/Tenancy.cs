namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// How many organizations one install serves, which decides whether a URL an organization admin registered is
/// untrusted input. Set in code, never from configuration. A shared install is <see cref="MultiTenant"/> and
/// reaches its own registries through <see cref="InternalScanTargets"/>.
/// </summary>
public enum Tenancy
{
    /// <summary>One install, many organizations, so an admin-registered URL is untrusted input.</summary>
    MultiTenant,

    /// <summary>
    /// One install, one organization, such as a developer's own machine. Its admin is also its operator, so
    /// a URL they register is trusted configuration.
    /// </summary>
    SingleTenant,
}
