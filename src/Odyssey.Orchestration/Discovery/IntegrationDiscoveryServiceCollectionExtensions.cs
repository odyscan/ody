using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Odyssey.Abstractions.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.Orchestration.Discovery.Providers;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Orchestration.Scanning.Probers;
using Odyssey.Npm.Discovery;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Orchestration.Discovery;

public static class IntegrationDiscoveryServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the discovery engine with the local file provider, the NuGet and npm discoverers and the
        /// enrichment-source resolver. A host adds other source providers on top through the same interfaces.
        /// </summary>
        public IServiceCollection AddIntegrationDiscovery()
        {
            services.AddOdysseyTelemetry(OrchestrationTelemetry.Source, OrchestrationTelemetry.Meter);
            services.AddSingleton(sp => ManifestFilter.From(
                sp.GetServices<IManifestPatternProvider>(),
                sp.GetKeyedServices<IProjectFileDiscoverer>(KeyedService.AnyKey)));

            services.AddSingleton<IDiscoveryFileProviderResolver, LocalDiscoveryFileProviderResolver>();

            services.AddNuGetDiscovery();
            services.AddNpmDiscovery();

            services.AddSingleton<IDiscoveryEngine, DiscoveryEngine>();

            services.TryAddScoped<IKnownEnrichmentSourceProvider, NoOpKnownEnrichmentSourceProvider>();
            services.AddEnrichmentProber();
            services.AddScoped<EnrichmentSourceResolver>();

            return services;
        }
    }
}
