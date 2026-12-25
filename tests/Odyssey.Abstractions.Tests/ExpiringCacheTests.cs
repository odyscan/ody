using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests;

public sealed class ExpiringCacheTests
{
    private static ExpiringCache<string, int> CreateCache(
        TimeProvider? timeProvider = null,
        int maxEntries = 4,
        IEqualityComparer<string>? keyComparer = null) =>
        new("Test", TimeSpan.FromMinutes(10), maxEntries, NullLogger.Instance, timeProvider ?? TimeProvider.System, keyComparer);

    [Test]
    public async Task TryGet_WithinTheWindow_ReturnsTheStoredValue()
    {
        var cache = CreateCache();
        cache.Set("a", 1);

        await Assert.That(cache.TryGet("a", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo(1);
    }

    [Test]
    public async Task TryGet_UnknownKey_ReturnsFalse()
    {
        await Assert.That(CreateCache().TryGet("missing", out _)).IsFalse();
    }

    [Test]
    public async Task TryGet_AfterTheWindowCloses_ReturnsFalse()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var cache = CreateCache(time);
        cache.Set("a", 1);

        time.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));

        await Assert.That(cache.TryGet("a", out _)).IsFalse();
    }

    [Test]
    public async Task TryGet_AtTheInstantTheWindowCloses_ReturnsFalse()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var cache = CreateCache(time);
        cache.Set("a", 1);

        time.Advance(TimeSpan.FromMinutes(10));

        await Assert.That(cache.TryGet("a", out _)).IsFalse();
    }

    [Test]
    public async Task Set_AfterTimeHasPassed_GivesTheEntryAFullWindow()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var cache = CreateCache(time);

        time.Advance(TimeSpan.FromMinutes(9));
        cache.Set("a", 1);
        time.Advance(TimeSpan.FromMinutes(9));

        await Assert.That(cache.TryGet("a", out _)).IsTrue()
            .Because("the window starts at Set, or a 30-second fetch would spend 30 seconds of its own entry's life");
    }

    [Test]
    public async Task Set_MoreKeysThanTheCapHolds_DoesNotGrowWithoutBound()
    {
        var cache = CreateCache(maxEntries: 4);

        for (var i = 0; i <= 4; i++)
            cache.Set($"key-{i}", i);

        await Assert.That(cache.TryGet("key-0", out _)).IsFalse();
    }

    [Test]
    public async Task Set_AKeyAFullCacheHolds_KeepsTheOthers()
    {
        var cache = CreateCache(maxEntries: 2);
        cache.Set("a", 1);
        cache.Set("b", 2);

        cache.Set("a", 3);

        await Assert.That(cache.TryGet("a", out var refreshed)).IsTrue();
        await Assert.That(refreshed).IsEqualTo(3);
        await Assert.That(cache.TryGet("b", out _)).IsTrue().Because("a refresh needs no room");
    }

    [Test]
    public async Task Set_AtTheCapWithSomeEntriesExpired_KeepsTheFreshOnes()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var cache = CreateCache(time, maxEntries: 4);
        cache.Set("expired-1", 1);
        cache.Set("expired-2", 2);
        time.Advance(TimeSpan.FromMinutes(10));
        cache.Set("fresh-1", 3);
        cache.Set("fresh-2", 4);

        cache.Set("fresh-3", 5);

        await Assert.That(cache.TryGet("fresh-1", out _)).IsTrue()
            .Because("dropping the expired entries makes room, so the fresh ones need not be cleared with them");
        await Assert.That(cache.TryGet("fresh-2", out _)).IsTrue();
        await Assert.That(cache.TryGet("fresh-3", out _)).IsTrue();
    }

    [Test]
    public async Task Set_FromConcurrentWriters_StaysWithinTheCap()
    {
        const int maxEntries = 8;
        var cache = CreateCache(maxEntries: maxEntries);

        await Task.WhenAll(Enumerable.Range(0, 64).Select(i =>
            Task.Run(() => cache.Set($"key-{i}", i))));

        var held = Enumerable.Range(0, 64).Count(i => cache.TryGet($"key-{i}", out _));

        await Assert.That(held).IsLessThanOrEqualTo(maxEntries);
    }

    [Test]
    public async Task TryGet_WithACaseInsensitiveComparer_TreatsSpellingsAsOneKey()
    {
        var cache = CreateCache(keyComparer: StringComparer.OrdinalIgnoreCase);
        cache.Set("Owner/Repo", 1);

        await Assert.That(cache.TryGet("owner/repo", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo(1);
    }

    [Test]
    public async Task GetOrAddAsync_ConcurrentMisses_RunTheFactoryOnce()
    {
        var cache = CreateCache();
        var firstIsRunning = new TaskCompletionSource();
        var releaseFirst = new TaskCompletionSource();
        var calls = 0;

        async Task<(int Value, bool Cache)> Factory(CancellationToken _)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                firstIsRunning.SetResult();
                await releaseFirst.Task;
            }

            return (42, true);
        }

        var first = cache.GetOrAddAsync("a", Factory, CancellationToken.None);
        await firstIsRunning.Task;
        var second = cache.GetOrAddAsync("a", Factory, CancellationToken.None);
        releaseFirst.SetResult();

        await Assert.That(await first).IsEqualTo(42);
        await Assert.That(await second).IsEqualTo(42);
        await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task GetOrAddAsync_ConcurrentMissesOnTwoSpellingsOfOneKey_RunTheFactoryOnce()
    {
        var cache = CreateCache(keyComparer: StringComparer.OrdinalIgnoreCase);
        var firstIsRunning = new TaskCompletionSource();
        var releaseFirst = new TaskCompletionSource();
        var calls = 0;

        async Task<(int Value, bool Cache)> Factory(CancellationToken _)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                firstIsRunning.SetResult();
                await releaseFirst.Task;
            }

            return (42, true);
        }

        var first = cache.GetOrAddAsync("Owner/Repo", Factory, CancellationToken.None);
        await firstIsRunning.Task;
        var second = cache.GetOrAddAsync("owner/repo", Factory, CancellationToken.None);
        releaseFirst.SetResult();

        await Assert.That(await second).IsEqualTo(42);
        await Assert.That(await first).IsEqualTo(42);
        await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task GetOrAddAsync_WhileAFetchIsRunning_HoldsItsGate()
    {
        var cache = CreateCache();
        var fetchIsRunning = new TaskCompletionSource();
        var releaseFetch = new TaskCompletionSource();

        var fetch = cache.GetOrAddAsync("a", async _ =>
        {
            fetchIsRunning.SetResult();
            await releaseFetch.Task;
            return (1, true);
        }, CancellationToken.None);
        await fetchIsRunning.Task;

        await Assert.That(cache.InFlightKeys).IsEqualTo(1);

        releaseFetch.SetResult();
        await fetch;
    }

    [Test]
    public async Task GetOrAddAsync_FactoryDeclinesToCache_DoesNotHoldTheValue()
    {
        var cache = CreateCache();

        var value = await cache.GetOrAddAsync("a", _ => Task.FromResult((7, false)), CancellationToken.None);

        await Assert.That(value).IsEqualTo(7);
        await Assert.That(cache.TryGet("a", out _)).IsFalse();
    }

    [Test]
    public async Task GetOrAddAsync_AlreadyCached_DoesNotRunTheFactory()
    {
        var cache = CreateCache();
        cache.Set("a", 1);

        var value = await cache.GetOrAddAsync(
            "a", _ => throw new InvalidOperationException("factory must not run"), CancellationToken.None);

        await Assert.That(value).IsEqualTo(1);
    }

    [Test]
    public async Task GetOrAddAsync_FactoryThrows_LeavesTheKeyFetchableAgain()
    {
        var cache = CreateCache();

        Func<CancellationToken, Task<(int Value, bool Cache)>> failing =
            _ => throw new InvalidOperationException("boom");

        await Assert.That(async () => await cache.GetOrAddAsync("a", failing, CancellationToken.None))
            .Throws<InvalidOperationException>();

        var value = await cache.GetOrAddAsync("a", _ => Task.FromResult((5, true)), CancellationToken.None);

        await Assert.That(value).IsEqualTo(5);
    }

    [Test]
    public async Task GetOrAddAsync_AfterTheFetches_HoldsNoGates()
    {
        var cache = CreateCache(maxEntries: 128);

        await Task.WhenAll(Enumerable.Range(0, 64).Select(i =>
            cache.GetOrAddAsync($"key-{i}", _ => Task.FromResult((i, true)), CancellationToken.None)));

        await Assert.That(cache.InFlightKeys).IsEqualTo(0)
            .Because("gates are keyed on untrusted input, so a gate that outlived its fetch would grow without bound");
    }
}
