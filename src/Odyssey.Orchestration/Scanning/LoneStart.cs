namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Lets a source's first requests through one at a time, as many as may fail before the scan gives up on it, so one
/// that is down does not get a request from every version being looked up.
/// </summary>
internal sealed class LoneStart
{
    private readonly SemaphoreSlim _turn = new(1, 1);
    private volatile int _answered;

    private bool IsOver => _answered >= SourceBudget.MaxFailedVersionsBeforeParking;

    public async Task<T> RunAsync<T>(Func<Task<T>> ask, CancellationToken cancellationToken)
    {
        if (IsOver)
            return await ask();

        await _turn.WaitAsync(cancellationToken);
        var isAlone = !IsOver;
        if (!isAlone)
            _turn.Release();

        try
        {
            return await ask();
        }
        finally
        {
            if (isAlone)
            {
                _answered++;
                _turn.Release();
            }
        }
    }
}
