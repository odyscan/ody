using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Discovery;

public sealed class TrackingReviewTextWriterTests
{
    private const int WideEnoughToNeverWrap = 240;

    [Test]
    public async Task Write_EmptyReview_StatesNothingToShow()
    {
        var text = Render(new TrackingReview([]));

        await Assert.That(text).Contains("No integrations to display.");
    }

    [Test]
    public async Task Write_SummaryRow_ShowsPerEcosystemCounts()
    {
        var review = TrackingReviewBuilder.Build(
        [
            Discovered("npm", "react", "18.3.1"),
            Discovered("npm", "lodash", "4.17.21"),
        ],
        [
            Persisted("npm", "lodash", "4.17.20"),
            Persisted("npm", "jquery", "3.6.0"),
        ]);

        var text = Render(review);

        await Assert.That(text).Contains("npm");
        await Assert.That(text).Contains("Found");
        await Assert.That(text).Contains("Removed");
    }

    [Test]
    public async Task Write_DetailRow_ShowsTrackedCheckboxNameStateAndManifests()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1", manifest: "web/package.json")],
            baseline: []);

        var text = Render(review);

        await Assert.That(text).Contains("[x]").Because("new rows start tracked");
        await Assert.That(text).Contains("react");
        await Assert.That(text).Contains("18.3.1");
        await Assert.That(text).Contains("new");
        await Assert.That(text).Contains("web/package.json");
    }

    [Test]
    public async Task Write_UntrackedRow_ShowsEmptyCheckbox()
    {
        var review = TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("npm", "react", "18.3.1", isTracked: false)]);

        var text = Render(review);

        await Assert.That(text).Contains("[ ]");
    }

    [Test]
    public async Task Write_RowWithScope_ShowsScopeColumnAndValue()
    {
        var review = TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("nuget", "acme.internal", "1.0.0", scope: "Private")]);

        var text = Render(review);

        await Assert.That(text).Contains("Scope");
        await Assert.That(text).Contains("Private");
    }

    [Test]
    public async Task Write_NoRowHasScope_OmitsScopeColumn()
    {
        var review = TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("npm", "react", "18.3.1")]);

        var text = Render(review);

        await Assert.That(text).DoesNotContain("Scope");
    }

    private static string Render(TrackingReview review)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = WideEnoughToNeverWrap;

        TrackingReviewTextWriter.Write(console, review);
        return writer.ToString();
    }

    private static ConsolidatedIntegration Discovered(
        string ecosystem, string identifier, string? version, string? manifest = null) =>
        new(ecosystem, identifier, version,
            [new IntegrationOccurrence(manifest ?? $"{identifier}/manifest", null, version, IsFrozen: false)]);

    private static PersistedIntegration Persisted(
        string ecosystem, string identifier, string? version, bool isTracked = true, string? scope = null) =>
        new(ecosystem, identifier, version, isTracked, FrozenState.None, [$"{identifier}/manifest"], Scope: scope);
}
