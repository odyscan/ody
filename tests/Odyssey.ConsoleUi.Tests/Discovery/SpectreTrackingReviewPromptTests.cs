using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Repl;
using Spectre.Console;
using Spectre.Console.Testing;

namespace Odyssey.ConsoleUi.Tests.Discovery;

public sealed class SpectreTrackingReviewPromptTests
{
    [Test]
    public async Task RunAsync_EmptyReview_ReturnsNoChangesWithoutPrompting()
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        var prompt = new SpectreTrackingReviewPrompt(console);

        var changes = await prompt.RunAsync(new TrackingReview([]), CancellationToken.None);

        await Assert.That(changes).IsEmpty();
        await Assert.That(writer.ToString()).Contains("No integrations to review.");
    }

    [Test]
    public async Task RunAsync_TogglingOnUntrackedRow_ReturnsTrackChange()
    {
        using var console = NewInteractiveConsole();
        console.Input.PushKey(ConsoleKey.Spacebar);
        console.Input.PushKey(ConsoleKey.Enter);
        var review = TrackingReviewBuilder.BuildFromPersisted([Persisted("npm", "react", isTracked: false)]);

        var changes = await new SpectreTrackingReviewPrompt(console).RunAsync(review, CancellationToken.None);

        var change = changes.Single();
        await Assert.That(change.Identifier).IsEqualTo("react");
        await Assert.That(change.IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_UntrackingTrackedRowConfirmAccepted_ReturnsUntrackChange()
    {
        using var console = NewInteractiveConsole();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Spacebar);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("y");
        var review = TrackingReviewBuilder.Build([Discovered("npm", "react")], baseline: []);

        var changes = await new SpectreTrackingReviewPrompt(console).RunAsync(review, CancellationToken.None);

        var change = changes.Single();
        await Assert.That(change.Identifier).IsEqualTo("react");
        await Assert.That(change.IsTracked).IsFalse();
    }

    [Test]
    public async Task RunAsync_UntrackingTrackedRowConfirmDeclined_ReturnsEmpty()
    {
        using var console = NewInteractiveConsole();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Spacebar);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("n");
        var review = TrackingReviewBuilder.Build([Discovered("npm", "react")], baseline: []);

        var changes = await new SpectreTrackingReviewPrompt(console).RunAsync(review, CancellationToken.None);

        await Assert.That(changes).IsEmpty();
    }

    [Test]
    public async Task RunAsync_TakingTheTerminal_StopsTheReplActivityBeforeItWrites()
    {
        var events = new List<string>();
        var indicator = new FakeReplActivityIndicator(events);
        ReplActivity.Current = indicator.Start("discover");

        try
        {
            using var inner = new StringWriter();
            var console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Ansi = AnsiSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
                Out = new AnsiConsoleOutput(new FakeReplActivityIndicator.LoggingWriter(events, inner)),
            });

            await new SpectreTrackingReviewPrompt(console).RunAsync(new TrackingReview([]), CancellationToken.None);

            await Assert.That(events).IsEquivalentTo(new List<string> { "start:discover", "stop", "output" });
        }
        finally
        {
            ReplActivity.Current = null;
        }
    }

    private static TestConsole NewInteractiveConsole()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        return console;
    }

    private static ConsolidatedIntegration Discovered(string ecosystem, string identifier) =>
        new(ecosystem, identifier, "1.0.0",
            [new IntegrationOccurrence($"{identifier}/manifest", null, "1.0.0", IsFrozen: false)]);

    private static PersistedIntegration Persisted(string ecosystem, string identifier, bool isTracked) =>
        new(ecosystem, identifier, "1.0.0", isTracked, FrozenState.None, [$"{identifier}/manifest"]);
}
