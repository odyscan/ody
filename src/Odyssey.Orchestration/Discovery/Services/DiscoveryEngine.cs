using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Providers;

namespace Odyssey.Orchestration.Discovery.Services;

/// <inheritdoc />
public sealed class DiscoveryEngine(
    IEnumerable<IDiscoveryFileProviderResolver> resolvers,
    IEnumerable<IEcosystemDiscoverer> ecosystemDiscoverers,
    ILogger<DiscoveryEngine> logger) : IDiscoveryEngine
{
    private readonly IReadOnlyList<IDiscoveryFileProviderResolver> _resolvers = [.. resolvers];
    private readonly IReadOnlyList<IEcosystemDiscoverer> _ecosystemDiscoverers = [.. ecosystemDiscoverers];

    public async Task<RepositoryDiscovery> DiscoverAsync(
        DiscoveryRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var activity = OrchestrationTelemetry.Source.StartActivity(OrchestrationTelemetry.DiscoverSpanName);
        activity?.SetTag("ecosystem.count", _ecosystemDiscoverers.Count);
        WarnWhenNoDiscoverers();

        try
        {
            var provider = ResolveProvider(request);
            var files = await provider.EnumerateFilesAsync(ct);
            activity?.SetTag("file.count", files.Count);

            var filter = request.Filter ?? DiscoveryFilter.None;
            var discovery = (await DiscoverEcosystemsAsync(files, provider, filter, ct)).ToDiscovery(filter);

            activity?.SetTag("integration.count", discovery.Integrations.Count);
            activity?.SetTag("transitive.count", discovery.TransitivePackages.Count);
            logger.LogInformation(
                "Discovery found {IntegrationCount} integration(s) across {EcosystemCount} ecosystem(s) from {FileCount} manifest file(s).",
                discovery.Integrations.Count, _ecosystemDiscoverers.Count, files.Count);
            return discovery;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private void WarnWhenNoDiscoverers()
    {
        if (_ecosystemDiscoverers.Count == 0)
        {
            logger.LogWarning(
                "No ecosystem discoverers are registered, so discovery finds nothing. " +
                "Check that AddNuGetDiscovery(), AddNpmDiscovery() or another ecosystem's setup ran at startup.");
        }
    }

    private IDiscoveryFileProvider ResolveProvider(DiscoveryRequest request)
    {
        var resolver = _resolvers.FirstOrDefault(r => r.CanResolve(request))
            ?? throw new InvalidOperationException(
                request.SourceKind is null
                    ? "No file provider handles this discovery source."
                    : $"No file provider handles the discovery source kind '{request.SourceKind}'.");
        return resolver.Create(request);
    }

    private async Task<EcosystemFindings> DiscoverEcosystemsAsync(
        IReadOnlyList<string> files, IDiscoveryFileProvider provider, DiscoveryFilter filter, CancellationToken ct)
    {
        var found = new EcosystemFindings();
        foreach (var discoverer in _ecosystemDiscoverers)
        {
            ct.ThrowIfCancellationRequested();
            if (filter.IncludesEcosystem(discoverer.Ecosystem))
            {
                found.Add(discoverer.Ecosystem, await discoverer.DiscoverAsync(files, provider, ct));
            }
        }

        return found;
    }

    /// <summary>What every ecosystem's discoverer found, in discoverer order.</summary>
    private sealed class EcosystemFindings
    {
        public List<ConsolidatedIntegration> Integrations { get; } = [];

        public List<TransitivePackage> Transitive { get; } = [];

        public List<string> LockedEcosystems { get; } = [];

        public List<string> FailedLockEcosystems { get; } = [];

        public List<string> FailedManifestEcosystems { get; } = [];

        public List<string> FailedManifests { get; } = [];

        public void Add(string ecosystem, EcosystemDiscovery found)
        {
            Integrations.AddRange(found.Integrations);
            Transitive.AddRange(found.TransitivePackages);
            if (found.HasLockFile)
                LockedEcosystems.Add(ecosystem);
            if (found.LockFileFailed)
                FailedLockEcosystems.Add(ecosystem);
            FailedManifests.AddRange(found.FailedManifests);
            if (found.ManifestFailed)
                FailedManifestEcosystems.Add(ecosystem);
        }

        public RepositoryDiscovery ToDiscovery(DiscoveryFilter filter)
        {
            var integrations = Integrations
                .Where(i => filter.Matches(i.Ecosystem, i.Identifier))
                .OrderBy(i => i.Ecosystem, StringComparer.Ordinal)
                .ThenBy(i => i.Identifier, StringComparer.Ordinal)
                .ToList();

            var transitive = Transitive
                .Where(p => filter.Matches(p.Ecosystem, p.Identifier))
                .OrderBy(p => p.Ecosystem, StringComparer.Ordinal)
                .ThenBy(p => p.Identifier, StringComparer.Ordinal)
                .ThenBy(p => p.Version, StringComparer.Ordinal)
                .ToList();

            return new RepositoryDiscovery(integrations, transitive, LockedEcosystems)
            {
                FailedLockEcosystems = FailedLockEcosystems,
                FailedManifestEcosystems = FailedManifestEcosystems,
                FailedManifests = FailedManifests,
            };
        }
    }
}
