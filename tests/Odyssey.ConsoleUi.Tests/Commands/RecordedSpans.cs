using System.Collections.Concurrent;
using System.Diagnostics;

namespace Odyssey.ConsoleUi.Tests.Commands;

/// <summary>
/// Tests run in parallel and share one static source, so each test keeps only the spans under its own
/// scope activity.
/// </summary>
internal sealed class RecordedSpans : IDisposable
{
    private const string ScopeSourceName = "Odyssey.ConsoleUi.Tests.CommandSpanScope";
    private static readonly ActivitySource ScopeSource = new(ScopeSourceName);

    private readonly ConcurrentQueue<Activity> _endedOnAnyThread = [];
    private readonly ActivityListener _listener;
    private readonly Activity _scope;

    public RecordedSpans()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source =>
                source.Name == ConsoleUiTelemetry.Name || source.Name == ScopeSourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.Parent == _scope)
                {
                    _endedOnAnyThread.Enqueue(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(_listener);
        _scope = ScopeSource.StartActivity("scope")!;
    }

    public IReadOnlyList<string> Names => [.. _endedOnAnyThread.Select(activity => activity.DisplayName)];

    public Activity Single(string name) => _endedOnAnyThread.Single(activity => activity.DisplayName == name);

    public void Dispose()
    {
        _scope.Dispose();
        _listener.Dispose();
    }
}
