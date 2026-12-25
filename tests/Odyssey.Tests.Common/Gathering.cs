namespace Odyssey.Tests.Common;

/// <summary>
/// Holds callers until <paramref name="size"/> are inside together, or a second has passed, and remembers the most there
/// were. One more than a limit shows that the limit is reached and never passed.
/// </summary>
public sealed class Gathering(int size)
{
    private readonly TaskCompletionSource _gathered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private int _inside;

    public int MostAtOnce { get; private set; }

    public async Task PassAsync()
    {
        lock (_lock)
        {
            MostAtOnce = Math.Max(MostAtOnce, ++_inside);
            if (_inside >= size)
                _gathered.TrySetResult();
        }

        await Task.WhenAny(_gathered.Task, Task.Delay(TimeSpan.FromSeconds(1)));
        _gathered.TrySetResult();
        lock (_lock)
            _inside--;
    }
}
