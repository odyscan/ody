using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm.Scanner;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Npm.Discovery;

public static class NpmDiscoveryServiceCollectionExtensions
{
    private const string EnrichmentDiscoveryClientName = "NpmEnrichmentDiscovery";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddNpmDiscovery()
        {
            services.AddOdysseyTelemetry(NpmTelemetry.Source);
            services.AddEcosystem<NpmEcosystem>();
            services.AddKeyedSingleton<IProjectFileDiscoverer, PackageJsonDiscoverer>(NpmEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, PackageLockDiscoverer>(NpmEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, YarnLockDiscoverer>(NpmEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, PnpmLockDiscoverer>(NpmEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, NodeVersionContextDiscoverer>(NpmEcosystem.Key);
            services.AddSingleton<IEcosystemDiscoverer, NpmEcosystemDiscoverer>();
            services.TryAddSingleton<IFileSystem, RealFileSystem>();
            services.TryAddSingleton<NpmConfigReader>();
            services.AddCredentialTrustPolicy();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IFeedCredentialReader, NpmCredentialReader>());

            services.AddHttpClient(EnrichmentDiscoveryClientName)
                .AddCredentialSafeRedirects(
                    HostNamedBy.Tenant,
                    automaticDecompression: DecompressionMethods.All,
                    maxResponseBytes: NpmRegistryClient.MaxPackumentBytes);

            services.TryAddEnumerable(ServiceDescriptor.Transient<IEnrichmentSourceDiscoverer, NpmEnrichmentSourceDiscoverer>(
                sp => ActivatorUtilities.CreateInstance<NpmEnrichmentSourceDiscoverer>(
                    sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(EnrichmentDiscoveryClientName))));

            return services;
        }
    }
}
