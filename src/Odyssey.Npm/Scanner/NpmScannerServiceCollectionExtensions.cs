using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Npm.Scanner;

public static class NpmScannerServiceCollectionExtensions
{
    internal const string RegistryClientName = "NpmRegistry";
    internal const string SearchClientName = "NpmSearch";

    /// <summary>
    /// The clients that retry by themselves. A host that adds a retry handler to every client removes it from these, or
    /// each attempt is retried again.
    /// </summary>
    public static IReadOnlyList<string> SelfRetryingClientNames { get; } = [RegistryClientName, SearchClientName];

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the npm registry and search clients, the <see cref="NpmVersionDetector"/> keyed under
        /// <see cref="NpmEcosystem.Key"/>, and the version metadata comparer.
        /// </summary>
        public IServiceCollection AddNpmScanner()
        {
            services.AddOdysseyTelemetry(NpmTelemetry.Source);
            services.AddEcosystem<NpmEcosystem>();
            services.AddOptions<NpmScannerOptions>();

            static int MaxRedirects(IServiceProvider sp) =>
                sp.GetRequiredService<IOptions<NpmScannerOptions>>().Value.MaxRedirects;
            static void AttemptTimeout(IServiceProvider sp, HttpClient client) =>
                client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<NpmScannerOptions>>().Value.RequestTimeoutSeconds);

            services.AddHttpClient<NpmRegistryClient>(RegistryClientName, AttemptTimeout)
                .AddCredentialSafeRedirects(
                    HostNamedBy.Tenant,
                    MaxRedirects,
                    automaticDecompression: DecompressionMethods.All,
                    maxResponseBytes: NpmRegistryClient.MaxPackumentBytes);
            services.AddHttpClient<INpmSearchClient, NpmSearchClient>(SearchClientName, AttemptTimeout)
                .AddCredentialSafeRedirects(
                    HostNamedBy.Tenant,
                    MaxRedirects,
                    automaticDecompression: DecompressionMethods.All);
            services.AddKeyedSingleton<IVersionDetector, NpmVersionDetector>(NpmEcosystem.Key);
            services.AddKeyedSingleton<IPublishedCommitReader, NpmCommitReader>(ScanSourceType.Npm);

            services.TryAddEnumerable(ServiceDescriptor.Singleton<IVersionMetadataComparer, NpmVersionMetadataComparer>());
            return services;
        }
    }
}
