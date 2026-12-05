using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Odyssey.Tests.Common;

/// <summary>
/// What a <see cref="MeterOutcomeCapture"/> has recorded so far. Dispose it to stop capturing; what was
/// captured stays readable.
/// </summary>
public sealed class MeterCapture<T>(ConcurrentQueue<T> items, MeterListener listener) : IReadOnlyCollection<T>, IDisposable
{
    public int Count => items.Count;

    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Dispose() => listener.Dispose();
}
