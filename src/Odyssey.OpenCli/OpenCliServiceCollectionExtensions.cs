using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.ConsoleUi.Logging;
using Odyssey.ConsoleUi.Telemetry;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.Orchestration.Advisories;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Scanning;
using Odyssey.Reporting.Generators;

namespace Odyssey.OpenCli;

/// <summary>Registers the scan, discovery and reporting engines the CLI runs in-process.</summary>
/// <remarks>
/// Tracing and metrics are process-level (<see cref="CliTraceExport"/>), not in this container.
/// A host that reuses these engines brings its own OpenTelemetry.
/// </remarks>
internal static class OpenCliServiceCollectionExtensions
{
    /// <summary>
    /// How many requests one client sends a host at once, however many packages a scan reads together. Well below the
    /// 100 GitHub allows; the rest wait their turn.
    /// </summary>
    internal const int MaxConnectionsPerHost = 16;

    private static readonly TimeSpan OsvTimeout = TimeSpan.FromSeconds(10);

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers logging to <paramref name="log"/> and the scan, discovery and reporting engines. Without a
        /// log, nothing is logged, as a test wants.
        /// </summary>
        public IServiceCollection AddOpenCliEngines(RunLog? log = null)
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddTenancy(Tenancy.SingleTenant);

            services.AddLogging(logging =>
            {
                if (log is not null)
                {
                    logging.AddOpenCliLog(log);
                }
            });

            services.AddIntegrationScanner();
            services.AddIntegrationDiscovery();

            services.AddRuleBasedReportGenerator(ServiceLifetime.Singleton);

            services.AddOsvAdvisoryClient(timeout: OsvTimeout);
            services.PostConfigureAll<HttpClientFactoryOptions>(client =>
                client.HttpMessageHandlerBuilderActions.Add(LimitConnections));
            services.AddScoped<AdvisoryScanPass>();
            services.AddSingleton<ISecurityAdvisoryProvider, PersistedAdvisoryProvider>();
            services.AddSingleton<OsvAdvisoryGate>();

            services.AddSingleton<IntegrationAdvisoryCheck>();
            services.AddSingleton<ReportInputsReader>();
            services.AddSingleton<MigrationGuideLookup>();
            services.AddSingleton<PublicApiLookup>();
            services.AddSingleton<UpdateReportPlanner>();
            services.AddSingleton<PrereleaseNotesLookup>();
            services.AddSingleton<UpdateReportWriter>();
            services.AddSingleton<IReportWriter, LocalReportWriter>();

            return services;
        }
    }

    private static void LimitConnections(HttpMessageHandlerBuilder builder)
    {
        if (builder.PrimaryHandler is SocketsHttpHandler handler)
        {
            handler.MaxConnectionsPerServer = MaxConnectionsPerHost;
        }
    }
}
