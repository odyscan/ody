using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// What <see cref="IntegrationScannerServiceSourceRecoveryTests"/> cannot time: failures and answers that overlap a wait.
/// </summary>
public sealed class SourceRecoveryTests
{
    /// <summary>Well under the wait on a real clock, so a test that times out was still waiting.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(3);

    private static readonly DateTimeOffset Start = new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Start);
    private readonly SourceRecovery _recovery;

    public SourceRecoveryTests() => _recovery = new SourceRecovery(_clock);

    [Test]
    public async Task RetryAsync_WhenALongerWaitIsStatedMeanwhile_WaitsForThatOne()
    {
        var recovery = new SourceRecovery(TimeProvider.System);
        var start = TimeProvider.System.GetUtcNow();
        var laterWait = start.AddMilliseconds(700);
        recovery.TryAllowRetry(start, start.AddMilliseconds(300));
        var retriedAt = recovery.RetryAsync(() => Task.FromResult(TimeProvider.System.GetUtcNow()), CancellationToken.None);

        recovery.TryAllowRetry(start, laterWait);

        await Assert.That(await retriedAt).IsGreaterThanOrEqualTo(laterWait);
    }

    [Test]
    public async Task RetryAsync_CancelledDuringTheWait_StopsAtOnce()
    {
        using var cancellation = new CancellationTokenSource();
        _recovery.TryAllowRetry(Start, null);
        var retry = _recovery.RetryAsync(() => Task.FromResult(true), cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.That(async () => await retry.WaitAsync(Soon)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task RetryAsync_OnceOneGotAnAnswer_LetsTheOthersGoTogether()
    {
        _recovery.TryAllowRetry(Start, null);
        _clock.Advance(SourceRecovery.UnstatedWait);
        var firstAnswer = new TaskCompletionSource();
        var slowAnswer = new TaskCompletionSource<bool>();
        var first = _recovery.RetryAsync(
            async () =>
            {
                await firstAnswer.Task;
                _recovery.RecordAnswer(_clock.GetUtcNow());
                return true;
            },
            CancellationToken.None);
        var slow = _recovery.RetryAsync(() => slowAnswer.Task, CancellationToken.None);
        var last = _recovery.RetryAsync(() => Task.FromResult(true), CancellationToken.None);

        firstAnswer.SetResult();

        await Assert.That(await last.WaitAsync(Soon)).IsTrue();
        await _recovery.WaitForRetriesAsync(CancellationToken.None).WaitAsync(Soon);
        slowAnswer.SetResult(true);
        await Task.WhenAll(first, slow);
    }

    [Test]
    public async Task WaitForRetriesAsync_WhileARetryIsOpen_HoldsTheVersionBack()
    {
        var answer = new TaskCompletionSource<bool>();
        var retry = _recovery.RetryAsync(() => answer.Task, CancellationToken.None);

        var held = _recovery.WaitForRetriesAsync(CancellationToken.None);

        await Assert.That(held.IsCompleted).IsFalse();
        answer.SetResult(true);
        await retry;
        await held.WaitAsync(Soon);
    }

    [Test]
    [Arguments(5, true)]
    [Arguments(6, false)]
    public async Task TryAllowRetry_WaitStatedLater_CountsFromTheFirstFailure(int statedSeconds, bool isAllowed)
    {
        _recovery.TryAllowRetry(Start, null);
        _clock.Advance(TimeSpan.FromSeconds(5));

        await Assert.That(_recovery.TryAllowRetry(Start, _clock.GetUtcNow().AddSeconds(statedSeconds))).IsEqualTo(isAllowed);
    }

    [Test]
    [Arguments(1, 8, true)]
    [Arguments(1, 3600, false)]
    [Arguments(7, 8, false)]
    public async Task TryAllowRetry_WaitStatedAfterTheSourceRecovered_IsJudgedByWhenItWasAsked(
        int askedAfterSeconds, int statedSeconds, bool isAllowed)
    {
        _recovery.TryAllowRetry(Start, null);
        _clock.Advance(SourceRecovery.UnstatedWait);
        _recovery.RecordAnswer(_clock.GetUtcNow());
        _clock.Advance(TimeSpan.FromSeconds(1));

        var allowed = _recovery.TryAllowRetry(
            Start.AddSeconds(askedAfterSeconds), _clock.GetUtcNow().AddSeconds(statedSeconds));

        await Assert.That(allowed).IsEqualTo(isAllowed);
    }
}
