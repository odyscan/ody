using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.NuGet.Discovery;
using Odyssey.NuGet.PublicApi;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.NuGet.Scanner;

public static class NuGetScannerServiceCollectionExtensions
{
    /// <summary>
    /// The cap on a feed response body. The feed and package authors choose the URLs, so a hostile one could
    /// otherwise send an endless body. Generous enough for any real registration page.
    /// </summary>
    internal const int MaxResponseBytes = 10 * 1024 * 1024;

    extension(IServiceCollection services)
    {
        /// <summary>Adds the NuGet detector and enricher. The host registers the <see cref="ILinkedNotesReader"/> they use.</summary>
        public IServiceCollection AddNuGetScanner()
        {
            services.AddOdysseyTelemetry(NuGetTelemetry.Source);
            services.AddEcosystem<NuGetEcosystem>();
            services.AddOptions<NuGetScannerOptions>();

            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<NuGetServiceIndex>();
            services.AddSingleton<INuGetServiceIndex>(sp => sp.GetRequiredService<NuGetServiceIndex>());

            services.AddPublicAddressGuard();
            services.AddFeedClient(NuGetFeed.HttpClientName, HostNamedBy.Tenant, MaxResponseBytes, o => o.RegistrationFetchTimeoutSeconds);
            services.AddFeedClient(NuGetFeed.PublicFetchHttpClientName, HostNamedBy.Feed, MaxResponseBytes, o => o.RegistrationFetchTimeoutSeconds);
            services.AddFeedClient(NuGetFeed.PackageHttpClientName, HostNamedBy.Tenant, NuGetPublicApiComparer.MaxPackageBytes, o => o.PackageDownloadTimeoutSeconds);
            services.AddFeedClient(NuGetFeed.PublicPackageHttpClientName, HostNamedBy.Feed, NuGetPublicApiComparer.MaxPackageBytes, o => o.PackageDownloadTimeoutSeconds);

            services.TryAddEnumerable(ServiceDescriptor.Singleton<IEnrichmentSourceDiscoverer, NuGetEnrichmentSourceDiscoverer>());

            services.AddSingleton<INuGetReleaseNotesProvider, NuGetReleaseNotesProvider>();
            services.AddKeyedSingleton<IVersionDetector, NuGetVersionDetector>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IVersionEnricher, NuGetMetadataEnricher>(ScanSourceType.NuGet);
            services.AddKeyedSingleton<IPublishedCommitReader, NuGetCommitReader>(ScanSourceType.NuGet);

            services.TryAddEnumerable(ServiceDescriptor.Singleton<IVersionMetadataComparer, NuGetVersionMetadataComparer>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IPublicApiComparer, NuGetPublicApiComparer>());
            return services;
        }

        private void AddFeedClient(
            string name, HostNamedBy namedBy, int maxResponseBytes, Func<NuGetScannerOptions, int> timeoutSeconds) =>
            services.AddHttpClient(name)
                .ConfigureHttpClient((sp, client) =>
                    client.Timeout = TimeSpan.FromSeconds(timeoutSeconds(sp.GetRequiredService<IOptions<NuGetScannerOptions>>().Value)))
                .AddCredentialSafeRedirects(
                    namedBy,
                    sp => sp.GetRequiredService<IOptions<NuGetScannerOptions>>().Value.MaxRedirects,
                    DecompressionMethods.All,
                    maxResponseBytes: maxResponseBytes);
    }
}
