using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Odyssey.Tests.Common;

/// <summary>
/// Captures what one instrument records on the test's own async flow while the listener runs. A parallel test
/// records on its own flow and is not captured, so an exact count or an empty result is safe to assert.
/// </summary>
/// <remarks>Start it from the test body or a sync helper: an <c>async</c> helper's flow ends when it returns,
/// and takes the capture with it. Work that suppresses execution-context flow is not captured.</remarks>
public static class MeterOutcomeCapture
{
    /// <summary>Listens to <paramref name="instrument"/> and returns the <c>outcome</c> tags it records.</summary>
    /// <param name="instrument">
    /// Taken instead of its name, so it exists before <see cref="MeterListener.Start"/> lists the published
    /// instruments and a lazy counter is not missed.
    /// </param>
    /// <remarks>The queue is concurrent: the callback runs on the recording thread while a test reads.</remarks>
    public static MeterCapture<string> ForOutcomeTag(Instrument instrument)
    {
        var outcomes = new ConcurrentQueue<string>();

        var listener = Listen<long>(instrument, (_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key != "outcome")
                    continue;

                outcomes.Enqueue(tag.Value as string ?? string.Empty);
            }
        });

        return new MeterCapture<string>(outcomes, listener);
    }

    /// <summary>
    /// Starts listening to <paramref name="instrument"/> and returns every measurement it records on this flow.
    /// </summary>
    /// <inheritdoc cref="ForOutcomeTag" path="/param"/>
    public static MeterCapture<Measurement<T>> OnThisFlow<T>(Instrument<T> instrument) where T : struct
    {
        var measurements = new ConcurrentQueue<Measurement<T>>();
        var listener = Listen<T>(instrument, (_, value, tags, _) => measurements.Enqueue(new Measurement<T>(value, tags)));
        return new MeterCapture<Measurement<T>>(measurements, listener);
    }

    extension<T>(Measurement<T> measurement) where T : struct
    {
        public string Tag(string key)
        {
            foreach (var tag in measurement.Tags)
            {
                if (tag.Key == key)
                    return tag.Value as string ?? string.Empty;
            }

            return string.Empty;
        }
    }

    /// <summary>The values of the <paramref name="keys"/> tags, joined by colons.</summary>
    public static string JoinTags<T>(this Measurement<T> measurement, params string[] keys) where T : struct =>
        string.Join(':', keys.Select(key => measurement.Tag(key)));

    private static MeterListener Listen<T>(Instrument instrument, MeasurementCallback<T> onMeasurement) where T : struct
    {
        var name = instrument.Name;

        var onThisFlow = new AsyncLocal<bool> { Value = true };

        var listener = new MeterListener
        {
            InstrumentPublished = (published, self) =>
            {
                if (published.Name == name)
                    self.EnableMeasurementEvents(published);
            },
        };

        listener.SetMeasurementEventCallback<T>((published, value, tags, state) =>
        {
            if (onThisFlow.Value)
                onMeasurement(published, value, tags, state);
        });
        listener.Start();
        return listener;
    }
}
