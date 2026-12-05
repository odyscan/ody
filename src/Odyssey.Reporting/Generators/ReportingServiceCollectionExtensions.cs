using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Reporting.Generators;

public static class ReportingServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers <see cref="RuleBasedReportGenerator"/> as the <see cref="IReportGenerator"/>.</summary>
        public IServiceCollection AddRuleBasedReportGenerator(ServiceLifetime lifetime)
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddOdysseyTelemetry(ReportingTelemetry.Source);
            services.Add(new ServiceDescriptor(typeof(IReportGenerator), typeof(RuleBasedReportGenerator), lifetime));
            return services;
        }
    }
}
