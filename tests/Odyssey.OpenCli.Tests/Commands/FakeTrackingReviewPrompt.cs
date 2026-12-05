using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Tests.Commands;

/// <summary>Answers every review with <paramref name="changes"/>, by default none.</summary>
/// <remarks>Here rather than in Odyssey.Tests.Common, which does not reference Odyssey.ConsoleUi.</remarks>
internal sealed class FakeTrackingReviewPrompt(IReadOnlyList<TrackingChange>? changes = null) : ITrackingReviewPrompt
{
    public int Calls { get; private set; }

    public TrackingReview? LastReview { get; private set; }

    public Task<IReadOnlyList<TrackingChange>> RunAsync(TrackingReview review, CancellationToken cancellationToken)
    {
        Calls++;
        LastReview = review;
        return Task.FromResult(changes ?? (IReadOnlyList<TrackingChange>)[]);
    }
}
