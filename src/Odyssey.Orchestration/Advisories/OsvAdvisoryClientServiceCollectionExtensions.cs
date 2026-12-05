using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Orchestration.Advisories;

public static class OsvAdvisoryClientServiceCollectionExtensions
{
    private static readonly Uri PublicOsvApi = new("https://api.osv.dev/");

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the OSV client against the public OSV API, or <paramref name="baseAddress"/> for a test or a
        /// mirror. The host picks the timeout that fits how it runs.
        /// </summary>
        public IServiceCollection AddOsvAdvisoryClient(
            TimeSpan timeout,
            Uri? baseAddress = null)
        {
            services.AddOdysseyTelemetry(OrchestrationTelemetry.Source, OrchestrationTelemetry.Meter);
            services.AddHttpClient<IOsvAdvisoryClient, OsvAdvisoryClient>(client =>
                {
                    client.BaseAddress = baseAddress ?? PublicOsvApi;
                    client.Timeout = timeout;
                })
                .AddCredentialSafeRedirects(
                    HostNamedBy.Operator, automaticDecompression: DecompressionMethods.All);

            return services;
        }
    }
}
