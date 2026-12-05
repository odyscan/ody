using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Odyssey.Abstractions.Telemetry;

public static class TelemetryServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Has the host's OpenTelemetry providers listen to a project's <paramref name="source"/> and
        /// <paramref name="meter"/>, and to the <see cref="OdysseyMetrics"/> meter its code may record on. Each
        /// project calls it from its own DI extension, so a host cannot miss a project it composes. Does nothing
        /// in a host without OpenTelemetry.
        /// </summary>
        public IServiceCollection AddOdysseyTelemetry(ActivitySource? source = null, Meter? meter = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            if (source is null && meter is null)
                throw new ArgumentException("Pass the project's source, its meter, or both.");

            if (source is not null)
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(source.Name));

            return services.ConfigureOpenTelemetryMeterProvider(metrics =>
            {
                metrics.AddMeter(OdysseyMetrics.MeterName);
                if (meter is not null)
                    metrics.AddMeter(meter.Name);
            });
        }
    }
}
