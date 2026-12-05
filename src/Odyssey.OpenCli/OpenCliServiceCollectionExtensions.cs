using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.Orchestration.Advisories;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Scanning;
using Odyssey.Reporting.Generators;
using Odyssey.ConsoleUi.Telemetry;

namespace Odyssey.OpenCli;

/// <summary>Registers the scan, discovery and reporting engines the CLI runs in-process.</summary>
/// <remarks>
/// Tracing and metrics are process-level (<see cref="CliTraceExport"/>), not in this container.
/// A host that reuses these engines brings its own OpenTelemetry.
/// </remarks>
internal static class OpenCliServiceCollectionExtensions
{
    private static readonly TimeSpan OsvTimeout = TimeSpan.FromSeconds(10);

    extension(IServiceCollection services)
    {
        /// <summary>Registers logging and the scan, discovery and reporting engines.</summary>
        /// <param name="verbose">
        /// When <c>true</c>, the console shows engine logs from <see cref="LogLevel.Information"/>, otherwise from
        /// <see cref="LogLevel.Warning"/>. Log export is not affected.
        /// </param>
        public IServiceCollection AddOpenCliEngines(
            bool verbose = false)
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddTenancy(Tenancy.SingleTenant);

            services.AddLogging(logging => logging.AddOpenCliConsole(verbose));

            services.AddIntegrationScanner();
            services.AddIntegrationDiscovery();

            services.AddRuleBasedReportGenerator(ServiceLifetime.Singleton);

            services.AddOsvAdvisoryClient(timeout: OsvTimeout);
            services.AddScoped<AdvisoryScanPass>();
            services.AddSingleton<ISecurityAdvisoryProvider, PersistedAdvisoryProvider>();
            services.AddSingleton<OsvAdvisoryGate>();

            services.AddSingleton<IntegrationAdvisoryCheck>();
            services.AddSingleton<ReportInputsReader>();
            services.AddSingleton<IReportWriter, LocalReportWriter>();

            return services;
        }
    }
}
