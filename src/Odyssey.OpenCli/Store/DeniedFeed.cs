using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// One feed a scan withheld a credential from, keyed like the inventory's feeds so the scan can match it
/// to their integrations. <paramref name="FeedUrl"/> is as stored on the inventory entry; <paramref name="Denial"/>
/// holds the host, the declaring config file and the reason.
/// </summary>
internal sealed record DeniedFeed(string Ecosystem, string FeedUrl, CredentialDenial Denial);
