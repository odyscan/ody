using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery.Tracking;

public sealed class TrackingReviewBuilderTests
{
    [Test]
    public async Task Build_DiscoveredNotInBaseline_IsNewAndDefaultsTracked()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1")],
            baseline: []);

        var row = Single(review);
        await Assert.That(row.State).IsEqualTo(ReviewState.New);
        await Assert.That(row.IsTracked).IsTrue();
    }

    [Test]
    public async Task Build_ExistingSameVersion_IsUnchangedAndKeepsBaselineTracking()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1")],
            [Persisted("npm", "react", "18.3.1", isTracked: false)]);

        var row = Single(review);
        await Assert.That(row.State).IsEqualTo(ReviewState.Unchanged);
        await Assert.That(row.IsTracked).IsFalse();
    }

    [Test]
    public async Task Build_ExistingDifferentResolvedVersion_IsUpdated()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1")],
            [Persisted("npm", "react", "18.2.0", isTracked: true)]);

        await Assert.That(Single(review).State).IsEqualTo(ReviewState.Updated);
    }

    [Test]
    public async Task Build_BaselineAbsentFromDiscovery_IsRemovedAndPreservesBaselineDetail()
    {
        var review = TrackingReviewBuilder.Build(
            discovered: [],
            [Persisted("npm", "jquery", "3.6.0", isTracked: true,
                frozen: FrozenState.Frozen, manifests: ["web/package.json"])]);

        var row = Single(review);
        await Assert.That(row.State).IsEqualTo(ReviewState.Removed);
        await Assert.That(row.IsTracked).IsTrue();
        await Assert.That(row.ResolvedVersion).IsEqualTo("3.6.0");
        await Assert.That(row.FrozenState).IsEqualTo(FrozenState.Frozen);
        await Assert.That(row.Manifests).IsEquivalentTo(new[] { "web/package.json" });
    }

    [Test]
    public async Task Build_NewOccurrenceAtDifferentVersionButResolvedUnchanged_IsNotUpdated()
    {
        var discovered = new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
        [
            new IntegrationOccurrence("src/A/A.csproj", null, "3.1.1", IsFrozen: false),
            new IntegrationOccurrence("src/B/B.csproj", null, "4.0.0", IsFrozen: false),
        ]);

        var review = TrackingReviewBuilder.Build(
            [discovered],
            [Persisted("nuget", "Serilog", "3.1.1", isTracked: true)]);

        await Assert.That(Single(review).State).IsEqualTo(ReviewState.Unchanged);
    }

    [Test]
    public async Task Build_FrozenStateAggregatedFromOccurrences()
    {
        var discovered = new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
        [
            new IntegrationOccurrence("src/A/A.csproj", null, "3.1.1", IsFrozen: true),
            new IntegrationOccurrence("src/B/B.csproj", null, "3.1.1", IsFrozen: false),
        ]);

        var review = TrackingReviewBuilder.Build([discovered], baseline: []);

        await Assert.That(Single(review).FrozenState).IsEqualTo(FrozenState.Partial);
    }

    [Test]
    public async Task Build_Manifests_AreDistinctAndOrdered()
    {
        var discovered = new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
        [
            new IntegrationOccurrence("src/B/B.csproj", null, "3.1.1", IsFrozen: false),
            new IntegrationOccurrence("src/A/A.csproj", null, "3.1.1", IsFrozen: false),
            new IntegrationOccurrence("src/A/A.csproj", "[3.1.1]", "3.1.1", IsFrozen: true),
        ]);

        var review = TrackingReviewBuilder.Build([discovered], baseline: []);

        await Assert.That(Single(review).Manifests).IsEquivalentTo(new[] { "src/A/A.csproj", "src/B/B.csproj" });
    }

    [Test]
    public async Task Build_GroupsOrderedByEcosystem_RowsOrderedByIdentifier()
    {
        var review = TrackingReviewBuilder.Build(
        [
            Discovered("npm", "react", "18.3.1"),
            Discovered("nuget", "Serilog", "3.1.1"),
            Discovered("npm", "lodash", "4.17.21"),
        ],
        baseline: []);

        await Assert.That(review.Groups.Select(g => g.Ecosystem)).IsEquivalentTo(new[] { "npm", "nuget" });
        var npm = review.Groups.First(g => g.Ecosystem == "npm");
        await Assert.That(npm.Rows.Select(r => r.Identifier)).IsEquivalentTo(new[] { "lodash", "react" });
    }

    [Test]
    public async Task Build_GroupCounts_ReflectStates()
    {
        var added = Discovered("npm", "react", "18.3.1");
        var updated = Discovered("npm", "lodash", "4.17.21");
        var unchanged = Discovered("npm", "axios", "1.6.0");
        var trackedBeforeUpdate = Persisted("npm", "lodash", "4.17.20", isTracked: true);
        var untracked = Persisted("npm", "axios", "1.6.0", isTracked: false);
        var removed = Persisted("npm", "jquery", "3.6.0", isTracked: true);

        var review = TrackingReviewBuilder.Build(
            [added, updated, unchanged],
            [trackedBeforeUpdate, untracked, removed]);

        var npm = review.Groups.Single();
        await Assert.That(npm.Found).IsEqualTo(3);
        await Assert.That(npm.New).IsEqualTo(1);
        await Assert.That(npm.Updated).IsEqualTo(1);
        await Assert.That(npm.Removed).IsEqualTo(1);
        await Assert.That(npm.Tracked).IsEqualTo(2).Because("a new row starts tracked, and a removed row is not counted");
    }

    [Test]
    public async Task BuildFromPersisted_AllRowsUnchanged_NoRemovedAndTrackingPreserved()
    {
        var review = TrackingReviewBuilder.BuildFromPersisted(
        [
            Persisted("npm", "react", "18.3.1", isTracked: true),
            Persisted("nuget", "Serilog", "3.1.1", isTracked: false),
        ]);

        await Assert.That(review.Groups.SelectMany(g => g.Rows).Select(r => r.State).Distinct())
            .IsEquivalentTo(new[] { ReviewState.Unchanged });
        var serilog = review.Groups.First(g => g.Ecosystem == "nuget").Rows.Single();
        await Assert.That(serilog.IsTracked).IsFalse();
    }

    [Test]
    public async Task Build_ThreadsBaselineScopeOntoMatchedAndRemovedRows()
    {
        var matched = Persisted("nuget", "Serilog", "3.1.1", isTracked: true, scope: "Public");
        var removed = Persisted("nuget", "Acme.Internal", "1.0.0", isTracked: true, scope: "Private");

        var review = TrackingReviewBuilder.Build([Discovered("nuget", "Serilog", "3.1.1")], [matched, removed]);

        var rows = review.Groups.Single().Rows;
        await Assert.That(rows.Single(r => r.Identifier == "Serilog").Scope).IsEqualTo("Public");
        await Assert.That(rows.Single(r => r.Identifier == "Acme.Internal").Scope).IsEqualTo("Private");
    }

    [Test]
    public async Task Build_NewRowWithoutBaseline_HasNoScope()
    {
        var review = TrackingReviewBuilder.Build([Discovered("npm", "react", "18.3.1")], baseline: []);

        await Assert.That(Single(review).Scope).IsNull();
    }

    [Test]
    public async Task BuildFromPersisted_PreservesScope()
    {
        var review = TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("nuget", "Acme.Internal", "1.0.0", isTracked: true, scope: "Private")]);

        await Assert.That(Single(review).Scope).IsEqualTo("Private");
    }

    [Test]
    public async Task Build_OrdersGroupsByEcosystemAndRowsByIdentifier()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("nuget", "b", "1.0.0"), Discovered("nuget", "a", "1.0.0"), Discovered("npm", "x", "1.0.0")],
            baseline: []);

        await Assert.That(review.Groups.Select(g => g.Ecosystem))
            .IsEquivalentTo(["npm", "nuget"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(review.Groups[1].Rows.Select(r => r.Identifier))
            .IsEquivalentTo(["a", "b"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    private static ReviewRow Single(TrackingReview review) =>
        review.Groups.SelectMany(g => g.Rows).Single();

    private static ConsolidatedIntegration Discovered(string ecosystem, string identifier, string? version) =>
        new(ecosystem, identifier, version,
            [new IntegrationOccurrence($"{identifier}/manifest", null, version, IsFrozen: false)]);

    private static PersistedIntegration Persisted(
        string ecosystem,
        string identifier,
        string? version,
        bool isTracked,
        FrozenState frozen = FrozenState.None,
        IReadOnlyList<string>? manifests = null,
        string? scope = null) =>
        new(ecosystem, identifier, version, isTracked, frozen, manifests ?? [$"{identifier}/manifest"],
            Scope: scope);
}
