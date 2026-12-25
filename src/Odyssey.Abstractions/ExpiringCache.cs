using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions;

/// <summary>
/// An in-memory cache for network fetches keyed by untrusted input, on a singleton that outlives a scan: entries
/// expire after <paramref name="duration"/> and the size is capped at <paramref name="maxEntries"/>. Reads are
/// lock-free; writes lock only to keep the cap. Pass <paramref name="keyComparer"/> when case does not matter, such
/// as for a DNS host. <paramref name="name"/> labels the eviction log line.
/// </summary>
public sealed class ExpiringCache<TKey, TValue>(
    string name,
    TimeSpan duration,
    int maxEntries,
    ILogger logger,
    TimeProvider timeProvider,
    IEqualityComparer<TKey>? keyComparer = null)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Entry> _entries = new ConcurrentDictionary<TKey, Entry>(keyComparer ?? EqualityComparer<TKey>.Default);
    private readonly string _name = name;
    private readonly TimeSpan _duration = duration;
    private readonly int _maxEntries = maxEntries;
    private readonly ILogger _logger = logger;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly Lock _writeLock = new();
    private readonly Dictionary<TKey, Gate> _gates = new Dictionary<TKey, Gate>(keyComparer ?? EqualityComparer<TKey>.Default);
    private readonly Lock _gatesLock = new();

    /// <summary>The value held under <paramref name="key"/>, if there is one and it has not expired.</summary>
    public bool TryGet(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry) && entry.ExpiresAt > _timeProvider.GetUtcNow())
        {
            value = entry.Value;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>
    /// The value under <paramref name="key"/>, fetched with <paramref name="factory"/> if missing; the factory also
    /// says whether to cache it, since an answer such as a rate limit must not be. One caller per key fetches at a
    /// time, on a per-key gate, so one caller's cancellation or exception never reaches another.
    /// </summary>
    public async Task<TValue> GetOrAddAsync(
        TKey key,
        Func<CancellationToken, Task<(TValue Value, bool Cache)>> factory,
        CancellationToken cancellationToken)
    {
        if (TryGet(key, out var cached))
            return cached;

        var gate = RentGate(key);
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
            try
            {
                if (TryGet(key, out cached))
                    return cached;

                var (value, cache) = await factory(cancellationToken);
                if (cache)
                    Set(key, value);

                return value;
            }
            finally
            {
                gate.Semaphore.Release();
            }
        }
        finally
        {
            ReturnGate(key, gate);
        }
    }

    /// <summary>How many keys are being fetched now. Lets a test prove no gate outlives its fetch.</summary>
    internal int InFlightKeys
    {
        get { lock (_gatesLock) return _gates.Count; }
    }

    private Gate RentGate(TKey key)
    {
        lock (_gatesLock)
        {
            if (!_gates.TryGetValue(key, out var gate))
            {
                gate = new Gate();
                _gates[key] = gate;
            }

            gate.Users++;
            return gate;
        }
    }

    private void ReturnGate(TKey key, Gate gate)
    {
        lock (_gatesLock)
        {
            if (--gate.Users > 0)
                return;

            _gates.Remove(key);
            gate.Semaphore.Dispose();
        }
    }

    private sealed class Gate
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int Users;
    }

    /// <summary>
    /// Holds <paramref name="value"/> for the cache's duration from now, so a slow fetch still gets its
    /// whole window.
    /// </summary>
    public void Set(TKey key, TValue value)
    {
        lock (_writeLock)
        {
            var now = _timeProvider.GetUtcNow();
            if (!_entries.ContainsKey(key))
                TrimIfFull(now);
            _entries[key] = new Entry(now + _duration, value);
        }
    }

    public void Remove(TKey key)
    {
        lock (_writeLock)
            _entries.TryRemove(key, out _);
    }

    private void TrimIfFull(DateTimeOffset now)
    {
        if (_entries.Count < _maxEntries)
            return;

        foreach (var (key, entry) in _entries)
        {
            if (entry.ExpiresAt <= now)
                _entries.TryRemove(key, out _);
        }

        if (_entries.Count >= _maxEntries)
        {
            _logger.LogDebug("{Cache} cache reached {MaxCacheEntries} entries; clearing it.", _name, _maxEntries);
            _entries.Clear();
        }
    }

    private readonly record struct Entry(DateTimeOffset ExpiresAt, TValue Value);
}
