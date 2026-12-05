using Odyssey.Abstractions.Discovery.Tracking;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// Shows a <see cref="TrackingReview"/> and returns the tracking changes the user confirmed. Returns an
/// empty list when nothing changed or the user declined to untrack.
/// </summary>
public interface ITrackingReviewPrompt
{
    Task<IReadOnlyList<TrackingChange>> RunAsync(TrackingReview review, CancellationToken cancellationToken);
}
