using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Odyssey.ConsoleUi.Telemetry;

/// <summary>Sends telemetry to the user's collector when an <c>OTEL_EXPORTER_OTLP_*ENDPOINT</c> variable is set.</summary>
/// <remarks>
/// Started once per process from <c>Program</c>, because only a .NET host builds a tracer registered in DI.
/// Each per-command container shares the one log exporter through <see cref="AddCliLogExport"/>.
/// </remarks>
public static class CliTraceExport
{
    private static readonly string[] EndpointVariables =
    [
        "OTEL_EXPORTER_OTLP_ENDPOINT",
        "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT",
        "OTEL_EXPORTER_OTLP_METRICS_ENDPOINT",
        "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT",
    ];

    private const string OdysseyPrefix = "Odyssey.*";

    private const int ShutdownTimeoutMilliseconds = 2000;

    internal static bool IsEnabled => IsEnabledBy(Environment.GetEnvironmentVariable);

    /// <summary>The one log exporter for the process, or <c>null</c> when trace export is off.</summary>
    internal static ILoggerProvider? LogProvider { get; private set; }

    internal static bool IsEnabledBy(Func<string, string?> environment) =>
        EndpointVariables.Any(variable => !string.IsNullOrWhiteSpace(environment(variable)));

    public static IDisposable? Start(string serviceName) =>
        IsEnabled
            ? Start(
                serviceName,
                tracing => tracing.AddOtlpExporter(),
                metrics => metrics.AddOtlpExporter(),
                logs => logs.AddOtlpExporter())
            : null;

    internal static IDisposable Start(
        string serviceName,
        Action<TracerProviderBuilder> exportTraces,
        Action<MeterProviderBuilder> exportMetrics,
        Action<OpenTelemetryLoggerOptions> exportLogs)
    {
        var resource = CliResource(serviceName);
        var tracing = Sdk.CreateTracerProviderBuilder().SetResourceBuilder(resource).AddCliTracing();
        exportTraces(tracing);
        var metrics = Sdk.CreateMeterProviderBuilder().SetResourceBuilder(resource).AddCliMetrics();
        exportMetrics(metrics);
        var logs = new ServiceCollection()
            .AddLogging(logging => logging.AddOpenTelemetry(options =>
            {
                options.SetResourceBuilder(resource);
                exportLogs(options);
            }))
            .BuildServiceProvider();

        LogProvider = logs.GetRequiredService<ILoggerProvider>();
        return new Providers(tracing.Build(), metrics.Build(), logs);
    }

    extension(TracerProviderBuilder tracing)
    {
        internal TracerProviderBuilder AddCliTracing() =>
            tracing.AddSource(OdysseyPrefix).AddHttpClientInstrumentation();
    }

    extension(MeterProviderBuilder metrics)
    {
        internal MeterProviderBuilder AddCliMetrics() =>
            metrics.AddMeter(OdysseyPrefix).AddHttpClientInstrumentation();
    }

    extension(ILoggingBuilder logging)
    {
        /// <summary>Sends this container's logs to the collector too. A no-op when trace export is off.</summary>
        public ILoggingBuilder AddCliLogExport() =>
            LogProvider is { } provider ? logging.AddProvider(provider) : logging;
    }

    private static ResourceBuilder CliResource(string serviceName)
    {
        var resource = ResourceBuilder.CreateDefault();
        return string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME"))
            ? resource.AddService(serviceName)
            : resource;
    }

    /// <summary>
    /// Disposing flushes the exporters. The SDK has no bounded shutdown for logs, so
    /// <c>OTEL_EXPORTER_OTLP_TIMEOUT</c> bounds that one.
    /// </summary>
    private sealed class Providers(TracerProvider tracer, MeterProvider meter, ServiceProvider logs) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                tracer.Shutdown(ShutdownTimeoutMilliseconds);
            }
            finally
            {
                try
                {
                    meter.Shutdown(ShutdownTimeoutMilliseconds);
                }
                finally
                {
                    LogProvider = null;
                    logs.Dispose();
                    tracer.Dispose();
                    meter.Dispose();
                }
            }
        }
    }
}
