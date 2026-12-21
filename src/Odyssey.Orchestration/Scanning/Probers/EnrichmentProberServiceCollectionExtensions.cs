using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.Orchestration.Scanning.Probers;

internal static class EnrichmentProberServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the prober, its HttpClient, options and address guard. Both scanning and discovery call
        /// this, so it is safe to call more than once.
        /// </summary>
        public IServiceCollection AddEnrichmentProber()
        {
            services.AddHttpClient(EnrichmentSourceProber.HttpClientName, client =>
            {
                client.DefaultRequestHeaders.UserAgent.Clear();
                client.DefaultRequestHeaders.Add("User-Agent", "Odyssey-EnrichmentProber");
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .AddCredentialSafeRedirects(HostNamedBy.Feed)
            .AddHttpMessageHandler(sp => new RateLimitedHostHandler(sp.GetRequiredService<RateLimitedHosts>()));

            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<RateLimitedHosts>();

            services.AddPublicAddressGuard();

            services.AddOptions<EnrichmentProberOptions>();

            services.TryAddSingleton<IEnrichmentSourceProber>(sp => new EnrichmentSourceProber(
                sp.GetRequiredService<IHttpClientFactory>(),
                sp.GetRequiredService<IOptions<EnrichmentProberOptions>>(),
                sp.GetRequiredService<ILogger<EnrichmentSourceProber>>(),
                sp.GetRequiredService<IPublicAddressGuard>(),
                sp.ResolveTenancy(),
                sp.GetService<AmbientGitHubTokenReader>()));

            services.TryAddSingleton(sp => new MigrationGuideFinder(
                sp.GetRequiredService<IHttpClientFactory>(),
                sp.GetRequiredService<ILogger<MigrationGuideFinder>>(),
                sp.ResolveTenancy(),
                sp.GetService<AmbientGitHubTokenReader>()));

            return services;
        }
    }
}
