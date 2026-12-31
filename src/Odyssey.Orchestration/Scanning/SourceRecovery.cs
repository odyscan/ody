namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// The one wait a failing source, or a kind of fallback read, gets per scan, shared by every version looked up
/// meanwhile. Its retries then take turns until one gets an answer, because a circuit breaker, which the host app may
/// add, lets one call through after its pause and refuses the rest.
/// </summary>
internal sealed class SourceRecovery(TimeProvider clock)
{
    /// <summary>The wait for a source that states none: past the five seconds a circuit breaker usually stays open.</summary>
    internal static readonly TimeSpan UnstatedWait = TimeSpan.FromSeconds(6);

    /// <summary>The longest wait a source may state and still be asked again in this scan.</summary>
    private static readonly TimeSpan LongestStatedWait = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly TaskCompletionSource _givenUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DateTimeOffset _firstFailure;
    private DateTimeOffset? _until;
    private volatile bool _hasRecovered;

    /// <summary>
    /// Whether a request sent at <paramref name="askedAt"/> that failed may be sent again. The first failure starts the
    /// wait, and those of requests sent before its end share it. A later one is retried at once, unless it states a wait.
    /// </summary>
    public bool TryAllowRetry(DateTimeOffset askedAt, DateTimeOffset? retryAfter)
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            var stated = retryAfter > now ? retryAfter : null;
            if (_until <= askedAt)
                return stated is null;

            if (_until is null)
                _firstFailure = now;
            if (stated > (_hasRecovered ? now : _firstFailure) + LongestStatedWait)
                return false;

            var until = stated ?? _until ?? now + UnstatedWait;
            if (!_hasRecovered && !(_until > until))
                _until = until;
            return true;
        }
    }

    /// <summary>Ends the turns when the source answered a request sent at <paramref name="askedAt"/>, after the wait.</summary>
    public void RecordAnswer(DateTimeOffset askedAt)
    {
        lock (_lock)
            _hasRecovered |= _until <= askedAt;
    }

    /// <summary>Ends the wait early, for a source the scan no longer asks.</summary>
    public void GiveUp() => _givenUp.TrySetResult();

    /// <summary>Holds a version back while another one waits for the source or retries it.</summary>
    public async Task WaitForRetriesAsync(CancellationToken cancellationToken)
    {
        if (_hasRecovered)
            return;

        await _turn.WaitAsync(cancellationToken);
        _turn.Release();
    }

    /// <summary>Runs <paramref name="retry"/> once the wait is over, in its turn while the source has not recovered.</summary>
    public async Task<T> RetryAsync<T>(Func<Task<T>> retry, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            await WaitItOutAsync(cancellationToken);
            if (!_hasRecovered)
                return await retry();
        }
        finally
        {
            _turn.Release();
        }

        return await retry();
    }

    /// <summary>Looks at the time again after each delay, since another version's failure may have made the wait longer.</summary>
    private async Task WaitItOutAsync(CancellationToken cancellationToken)
    {
        while (!_givenUp.Task.IsCompleted && Remaining() is var wait && wait > TimeSpan.Zero)
        {
            await Task.WhenAny(Task.Delay(wait, clock, cancellationToken), _givenUp.Task);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private TimeSpan Remaining()
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            return (_until ?? now) - now;
        }
    }
}
