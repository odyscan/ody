using System.Diagnostics.Metrics;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Telemetry;

/// <summary>A measurement a concurrent test records arrives on another async flow and must not be captured.</summary>
public sealed class MeterOutcomeCaptureTests
{
    [Test]
    public async Task OnThisFlow_CapturesAMeasurementRecordedAcrossAnAwait()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var counter = meter.CreateCounter<long>("captured");

        using var measurements = MeterOutcomeCapture.OnThisFlow(counter);

        await Task.Yield();
        counter.Add(2, new KeyValuePair<string, object?>("outcome", "ok"));

        var measurement = measurements.Single();
        await Assert.That(measurement.Value).IsEqualTo(2);
        await Assert.That(measurement.Tags[0]).IsEqualTo(new KeyValuePair<string, object?>("outcome", "ok"));
    }

    [Test]
    public async Task OnThisFlow_IgnoresAMeasurementRecordedOnAnotherFlow()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var counter = meter.CreateCounter<long>("ignored");

        using var measurements = MeterOutcomeCapture.OnThisFlow(counter);

        Task concurrentTest;
        using (ExecutionContext.SuppressFlow())
            concurrentTest = Task.Run(() => counter.Add(1));
        await concurrentTest;

        await Assert.That(measurements).IsEmpty();
    }

    [Test]
    public async Task OnThisFlow_IgnoresAnotherInstrument()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var watched = meter.CreateCounter<long>("watched");
        var other = meter.CreateCounter<long>("other");

        using var measurements = MeterOutcomeCapture.OnThisFlow(watched);

        other.Add(1);
        watched.Add(2);

        await Assert.That(measurements.Select(m => m.Value)).IsEquivalentTo([2L]);
    }

    [Test]
    public async Task OnThisFlow_StopsCapturingOnceTheListenerIsDisposed()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var counter = meter.CreateCounter<long>("disposed");

        var measurements = MeterOutcomeCapture.OnThisFlow(counter);
        counter.Add(1);
        measurements.Dispose();
        counter.Add(2);

        await Assert.That(measurements.Select(m => m.Value)).IsEquivalentTo([1L]);
    }

    [Test]
    public async Task ForOutcomeTag_IgnoresAMeasurementRecordedOnAnotherFlow()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var counter = meter.CreateCounter<long>("tagged");

        using var outcomes = MeterOutcomeCapture.ForOutcomeTag(counter);

        Task concurrentTest;
        using (ExecutionContext.SuppressFlow())
            concurrentTest = Task.Run(() => counter.Add(1, new KeyValuePair<string, object?>("outcome", "theirs")));
        await concurrentTest;
        counter.Add(1, new KeyValuePair<string, object?>("outcome", "ours"));

        await Assert.That(outcomes).IsEquivalentTo(["ours"]);
    }

    [Test]
    public async Task OnThisFlow_StartedInASyncHelper_StillCapturesTheCallersFlow()
    {
        using var meter = new Meter(nameof(MeterOutcomeCaptureTests));
        var counter = meter.CreateCounter<long>("helper");

        using var measurements = CaptureThroughAHelper(counter);

        await Task.Yield();
        counter.Add(3);

        await Assert.That(measurements.Select(m => m.Value)).IsEquivalentTo([3L])
            .Because("callers often start a capture in a sync helper, so the scope must survive its return");
    }

    [Test]
    public async Task JoinTags_JoinsTheNamedTagsInOrder_EmptyForAMissingOne()
    {
        var measurement = new Measurement<long>(1, new KeyValuePair<string, object?>("b", "2"), new("a", "1"));

        await Assert.That(measurement.JoinTags("a", "missing", "b")).IsEqualTo("1::2");
    }

    private static MeterCapture<Measurement<long>> CaptureThroughAHelper(Counter<long> counter) =>
        MeterOutcomeCapture.OnThisFlow(counter);
}
