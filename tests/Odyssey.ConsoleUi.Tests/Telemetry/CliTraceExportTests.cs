using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Telemetry;
using Odyssey.ConsoleUi.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Odyssey.ConsoleUi.Tests.Telemetry;

public sealed class CliTraceExportTests
{
    [Test]
    public async Task IsEnabled_NoEndpointVariable_IsFalse()
    {
        await Assert.That(CliTraceExport.IsEnabledBy(_ => null)).IsFalse();
        await Assert.That(CliTraceExport.IsEnabledBy(_ => "  ")).IsFalse();
    }

    [Test]
    [Arguments("OTEL_EXPORTER_OTLP_ENDPOINT")]
    [Arguments("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT")]
    [Arguments("OTEL_EXPORTER_OTLP_METRICS_ENDPOINT")]
    [Arguments("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT")]
    public async Task IsEnabled_AnyOtlpEndpointVariable_IsTrue(string variable)
    {
        await Assert.That(CliTraceExport.IsEnabledBy(name => name == variable ? "http://localhost:4317" : null)).IsTrue();
    }

    [Test]
    [Arguments("Odyssey.Orchestration")]
    [Arguments(ConsoleUiTelemetry.Name)]
    [Arguments("Odyssey.Some.Engine.Added.Later")]
    public async Task Tracing_AnyOdysseySource_ReachesTheTracer(string sourceName)
    {
        var ended = new ConcurrentQueue<string>();
        using var tracer = Sdk.CreateTracerProviderBuilder()
            .AddCliTracing()
            .AddProcessor(new RecordingSpans(ended))
            .Build();
        using var source = new ActivitySource(sourceName);
        var spanName = $"probe {Guid.NewGuid():N}";

        source.StartActivity(spanName)?.Dispose();

        await Assert.That(ended).Contains(spanName);
    }

    [Test]
    public async Task Tracing_WhenTheSdkIsDisabled_ExportsNothing()
    {
        var ended = new ConcurrentQueue<string>();
        var sdkDisabled = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OTEL_SDK_DISABLED"] = "true" })
            .Build();
        using var tracer = Sdk.CreateTracerProviderBuilder()
            .ConfigureServices(services => services.AddSingleton<IConfiguration>(sdkDisabled))
            .AddCliTracing()
            .AddProcessor(new RecordingSpans(ended))
            .Build();
        using var source = new ActivitySource(ConsoleUiTelemetry.Name);
        var spanName = $"probe {Guid.NewGuid():N}";

        source.StartActivity(spanName)?.Dispose();

        await Assert.That(ended).DoesNotContain(spanName).Because("no code of ours reads OTEL_SDK_DISABLED; the SDK reads it from the environment");
    }

    [Test]
    [Arguments(OdysseyMetrics.MeterName)]
    [Arguments("Odyssey.Some.Engine.Added.Later")]
    public async Task Metrics_AnyOdysseyMeter_ReachesTheMeter(string meterName)
    {
        var exported = new ConcurrentQueue<string>();
        using var provider = Sdk.CreateMeterProviderBuilder()
            .AddCliMetrics()
            .AddReader(new BaseExportingMetricReader(new RecordingMetrics(exported)))
            .Build();
        using var meter = new Meter(meterName);
        var counterName = $"probe_{Guid.NewGuid():N}";

        meter.CreateCounter<long>(counterName).Add(1);
        provider.ForceFlush();

        await Assert.That(exported).Contains(counterName);
    }

    [Test]
    [NotInParallel(nameof(CliTraceExport))]
    public async Task Dispose_FlushesTheSpansTheBatchExporterStillHolds()
    {
        var exported = new ConcurrentQueue<string>();
        var spanName = $"probe {Guid.NewGuid():N}";
        using var source = new ActivitySource(ConsoleUiTelemetry.Name);
        using (CliTraceExport.Start(
            "Odyssey Test CLI",
            tracing => tracing.AddProcessor(new BatchActivityExportProcessor(new RecordingExporter(exported))),
            _ => { },
            _ => { }))
        {
            source.StartActivity(spanName)?.Dispose();
        }

        await Assert.That(exported).Contains(spanName);
    }

    [Test]
    [NotInParallel(nameof(CliTraceExport))]
    public async Task LogExport_WhileStarted_HandsInformationToTheCollector()
    {
        var exported = new ConcurrentQueue<string>();
        var message = $"probe {Guid.NewGuid():N}";
        using (CliTraceExport.Start(
            "Odyssey Test CLI",
            _ => { },
            _ => { },
            logs =>
            {
                logs.IncludeFormattedMessage = true;
                logs.AddProcessor(new RecordingLogs(exported));
            }))
        {
            await using var host = new ServiceCollection().AddLogging(b => b.AddCliLogExport()).BuildServiceProvider();

            host.GetRequiredService<ILoggerFactory>().CreateLogger("probe").LogInformation(message);
        }

        await Assert.That(exported).Contains(message);
    }

    [Test]
    [NotInParallel(nameof(CliTraceExport))]
    public async Task LogExport_NotStarted_AddsNoProvider()
    {
        await using var host = new ServiceCollection().AddLogging(b => b.AddCliLogExport()).BuildServiceProvider();

        await Assert.That(host.GetServices<ILoggerProvider>()).IsEmpty();
    }

    private sealed class RecordingSpans(ConcurrentQueue<string> ended) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => ended.Enqueue(data.DisplayName);
    }

    private sealed class RecordingExporter(ConcurrentQueue<string> exported) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var activity in batch)
            {
                exported.Enqueue(activity.DisplayName);
            }

            return ExportResult.Success;
        }
    }

    private sealed class RecordingMetrics(ConcurrentQueue<string> exported) : BaseExporter<Metric>
    {
        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                exported.Enqueue(metric.Name);
            }

            return ExportResult.Success;
        }
    }

    private sealed class RecordingLogs(ConcurrentQueue<string> exported) : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data) => exported.Enqueue(data.FormattedMessage ?? string.Empty);
    }
}
