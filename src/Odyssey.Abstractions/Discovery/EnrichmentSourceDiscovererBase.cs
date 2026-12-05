using System.Diagnostics;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Base for a registry's enrichment-source discoverer. It runs every call in one span tagged with the package id,
/// skips a package id that cannot go in a URL path, counts each hint found, and reads an anonymous request the
/// registry refuses as no hint. A subclass supplies the read and its own log lines.
/// </summary>
public abstract class EnrichmentSourceDiscovererBase(ActivitySource activitySource, string spanName)
    : IEnrichmentSourceDiscoverer
{
    /// <inheritdoc />
    public abstract string Ecosystem { get; }

    /// <inheritdoc />
    public async Task<EnrichmentHint?> DiscoverAsync(
        string integrationId,
        string primarySourceUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        using var activity = activitySource.StartActivity(spanName);
        activity?.SetTag("integration.id", integrationId);

        try
        {
            if (!TryLocatePackage(integrationId, primarySourceUrl, out var location))
            {
                LogUnusableId(UriPathSegmentExtensions.UnusableSegmentMessage(integrationId));
                return null;
            }

            var hint = await FindAsync(location, primarySourceUrl, credential, cancellationToken);
            if (hint is not null)
            {
                OdysseyMetrics.EnrichmentSourcesDiscovered.Add(
                    1, new KeyValuePair<string, object?>("ecosystem", Ecosystem));
            }

            return hint;
        }
        catch (HttpRequestException ex) when (credential.IsAnonymous && ex.IsAuthRefusal)
        {
            LogNeedsCredential(ex, integrationId, primarySourceUrl.ToCredentialSafeUrl());
            return null;
        }
    }

    /// <summary>
    /// Where the registry serves <paramref name="integrationId"/>, as a URL or a path segment, whichever the subclass's
    /// read takes; false when the id cannot go in a URL path.
    /// </summary>
    protected abstract bool TryLocatePackage(string integrationId, string primarySourceUrl, out string location);

    /// <summary>The package's URLs, read from <paramref name="location"/>, or null when it names none.</summary>
    protected abstract Task<EnrichmentHint?> FindAsync(
        string location, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken);

    /// <summary>Warns that the package was skipped, and why.</summary>
    protected abstract void LogUnusableId(string reason);

    /// <summary>
    /// Notes, below Warning, that an anonymous read was refused, naming the package and the redacted registry URL.
    /// </summary>
    protected abstract void LogNeedsCredential(HttpRequestException exception, string integrationId, string safeRegistryUrl);
}
