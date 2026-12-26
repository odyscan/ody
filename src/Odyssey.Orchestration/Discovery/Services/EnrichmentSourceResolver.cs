using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Discovery.KnownSources;
using IEnrichmentSourceDiscoverer = Odyssey.Abstractions.Discovery.IEnrichmentSourceDiscoverer;
using IKnownEnrichmentSourceProvider = Odyssey.Abstractions.Discovery.IKnownEnrichmentSourceProvider;

namespace Odyssey.Orchestration.Discovery.Services;

/// <summary>
/// Finds a package's enrichment sources: the known ones, else those probed from its listed repository
/// (<see cref="KnownRepositories"/>), else from the hints in its metadata. Stores nothing. A failed metadata read or
/// probe throws instead of returning empty, so a caller never records a failure as "found nothing".
/// </summary>
public sealed class EnrichmentSourceResolver(
    IEnumerable<IEnrichmentSourceDiscoverer> discoverers,
    IEnrichmentSourceProber prober,
    IKnownEnrichmentSourceProvider knownSources,
    ILogger<EnrichmentSourceResolver> logger)
{
    private readonly IReadOnlyDictionary<string, IEnrichmentSourceDiscoverer> _discoverers = discoverers.ByEcosystem();

    /// <summary>
    /// The enrichment sources for the package, or empty when no discoverer handles the ecosystem, no hints
    /// are found or probing finds nothing. <paramref name="ecosystem"/> selects the discoverer, which reads the
    /// metadata of <paramref name="integrationName"/> from <paramref name="registrySourceUrl"/>.
    /// <paramref name="credential"/> is the feed's credential, given to the discoverer only, never to the prober.
    /// </summary>
    public async Task<IReadOnlyList<DiscoveredEnrichmentSource>> ResolveAsync(
        string ecosystem,
        string integrationName,
        string registrySourceUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        using var activity = OrchestrationTelemetry.Source.StartActivity(OrchestrationTelemetry.EnrichmentResolveSpanName);
        activity?.SetTag(OrchestrationTelemetry.EcosystemTag, ecosystem);
        activity?.SetTag(OrchestrationTelemetry.IntegrationNameTag, integrationName);

        var known = await ReuseKnownAsync(ecosystem, integrationName, activity, cancellationToken);
        if (known.Count > 0)
        {
            return known;
        }

        var hint = KnownRepositories.Of(ecosystem, integrationName) is { } listed
            ? EnrichmentHint.From((listed.Url, UrlKind.Repository))
            : await DiscoverHintAsync(ecosystem, integrationName, registrySourceUrl, credential, activity, cancellationToken);
        if (hint is null)
        {
            return [];
        }

        return await ProbeAsync(hint, ecosystem, integrationName, activity, cancellationToken);
    }

    private async Task<IReadOnlyList<DiscoveredEnrichmentSource>> ReuseKnownAsync(
        string ecosystem, string integrationName, Activity? activity, CancellationToken cancellationToken)
    {
        var known = await knownSources.GetKnownSourcesAsync(ecosystem, integrationName, cancellationToken);
        if (known.Count > 0)
        {
            activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeReuse);
            OrchestrationTelemetry.EnrichmentSourcesResolved.Add(
                known.Count, new KeyValuePair<string, object?>(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeReuse));
        }

        return known;
    }

    private async Task<EnrichmentHint?> DiscoverHintAsync(
        string ecosystem,
        string integrationName,
        string registrySourceUrl,
        AuthCredential credential,
        Activity? activity,
        CancellationToken cancellationToken)
    {
        var discoverer = _discoverers.GetValueOrDefault(ecosystem);
        if (discoverer is null)
        {
            logger.LogDebug("No enrichment-source discoverer handles ecosystem '{Ecosystem}'.", ecosystem);
            activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeNoDiscoverer);
            return null;
        }

        EnrichmentHint? hint;
        try
        {
            hint = await discoverer.DiscoverAsync(integrationName, registrySourceUrl, credential, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeFailed);
            throw;
        }

        if (hint is null)
        {
            activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeEmpty);
        }

        return hint;
    }

    private async Task<IReadOnlyList<DiscoveredEnrichmentSource>> ProbeAsync(
        EnrichmentHint hint, string ecosystem, string integrationName, Activity? activity, CancellationToken cancellationToken)
    {
        IReadOnlyList<DiscoveredEnrichmentSource> resolved;
        try
        {
            resolved = await prober.ProbeAsync(hint, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeFailed);
            throw;
        }

        activity?.SetTag(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeProbe);
        activity?.SetTag(OrchestrationTelemetry.CountTag, resolved.Count);
        if (resolved.Count > 0)
        {
            OrchestrationTelemetry.EnrichmentSourcesResolved.Add(
                resolved.Count, new KeyValuePair<string, object?>(OrchestrationTelemetry.OutcomeTag, OrchestrationTelemetry.OutcomeProbe));
        }
        else
        {
            logger.LogDebug(
                "Probing found no enrichment sources for '{Ecosystem}/{IntegrationName}'.",
                ecosystem, integrationName);
        }

        return resolved;
    }
}
