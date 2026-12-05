namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Who chose the URL a client dials: the install, an organization admin, or a feed. Only the admin case
/// depends on <see cref="Tenancy"/>.
/// </summary>
public enum HostNamedBy
{
    /// <summary>
    /// The install itself, such as a fixed base address or a feed a developer named in their own checkout.
    /// Always screened at <see cref="ScreeningLevel.Floor"/>.
    /// </summary>
    Operator,

    /// <summary>
    /// An organization admin, through a registered source or repository URL. The only case listed ranges
    /// apply to.
    /// </summary>
    Tenant,

    /// <summary>
    /// A feed or its metadata, such as a <c>releaseNotes</c> value or a probe candidate. Always fully
    /// screened, since a hostile feed is just as hostile on a single-tenant install.
    /// </summary>
    Feed,
}
