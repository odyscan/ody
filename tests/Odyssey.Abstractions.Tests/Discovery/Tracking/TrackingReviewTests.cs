using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery.Tracking;

public sealed class TrackingReviewTests
{
    [Test]
    public async Task ComputeChanges_NoFlips_EmitsNothing()
    {
        var review = ReviewOf(
            Row("npm", "react", isTracked: true),
            Row("npm", "lodash", isTracked: false));

        var changes = review.ComputeChanges([("npm", "react")]);

        await Assert.That(changes).IsEmpty();
    }

    [Test]
    public async Task ComputeChanges_TrackedNowUntracked_EmitsUntrack()
    {
        var review = ReviewOf(Row("npm", "react", isTracked: true));

        var changes = review.ComputeChanges(trackedAfter: []);

        var change = changes.Single();
        await Assert.That(change.Identifier).IsEqualTo("react");
        await Assert.That(change.IsTracked).IsFalse();
    }

    [Test]
    public async Task ComputeChanges_UntrackedNowTracked_EmitsTrack()
    {
        var review = ReviewOf(Row("npm", "lodash", isTracked: false));

        var changes = review.ComputeChanges([("npm", "lodash")]);

        var change = changes.Single();
        await Assert.That(change.Identifier).IsEqualTo("lodash");
        await Assert.That(change.IsTracked).IsTrue();
    }

    [Test]
    public async Task ComputeChanges_RemovedRow_CanBeUntracked()
    {
        var review = ReviewOf(Row("npm", "jquery", isTracked: true, state: ReviewState.Removed));

        var changes = review.ComputeChanges(trackedAfter: []);

        await Assert.That(changes.Single().IsTracked).IsFalse();
    }

    [Test]
    public async Task ComputeChanges_OnlyChangedRows_AcrossGroups()
    {
        var toUntrack = Row("npm", "react", isTracked: true);
        var toTrack = Row("nuget", "Serilog", isTracked: false);
        var review = ReviewOf(toUntrack, toTrack);

        var changes = review.ComputeChanges([(toTrack.Ecosystem, toTrack.Identifier)]);

        await Assert.That(changes.Select(c => (c.Identifier, c.IsTracked)))
            .IsEquivalentTo(new[] { ("react", false), ("Serilog", true) });
    }

    private static ReviewRow Row(
        string ecosystem, string identifier, bool isTracked, ReviewState state = ReviewState.Unchanged) =>
        new(ecosystem, identifier, "1.0.0", isTracked, FrozenState.None, [$"{identifier}/manifest"], state);

    private static TrackingReview ReviewOf(params ReviewRow[] rows)
    {
        var groups = rows
            .GroupBy(r => r.Ecosystem, StringComparer.Ordinal)
            .Select(g => new EcosystemGroup(g.Key, g.ToList()))
            .ToList();
        return new TrackingReview(groups);
    }
}
