using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Npm;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests;

public sealed class RuleBasedReportGeneratorTelemetryTests
{
    private const string TelemetryTestIntegration = "TelemetryTestLib-unique";

    [Test]
    public async Task GenerateAsync_EmitsSpan_WithIntegrationNameAndVersionTags()
    {
        using var spans = new SpanCapture();

        var generator = new RuleBasedReportGenerator(NullLogger<RuleBasedReportGenerator>.Instance, []);
        var request = new ReportRequest(
            IntegrationName: TelemetryTestIntegration,
            Ecosystem: NpmEcosystem.Key,
            FromVersion: "1.0.0",
            ToVersion: "2.0.0",
            VersionChangelogs: []);

        await generator.GenerateAsync(request, CancellationToken.None);

        var span = spans.SpanFor(TelemetryTestIntegration);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("integration.name")?.ToString()).IsEqualTo(TelemetryTestIntegration);
        await Assert.That(span.GetTagItem("version.from")?.ToString()).IsEqualTo("1.0.0");
        await Assert.That(span.GetTagItem("version.to")?.ToString()).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// A falling classified-to-scanned ratio is the only sign that a changelog style stopped matching.
    /// </summary>
    [Test]
    public async Task GenerateAsync_EmitsSpan_WithChangelogSignalTags()
    {
        const string integration = "SignalTagTestLib-unique";

        using var spans = new SpanCapture();

        var generator = new RuleBasedReportGenerator(NullLogger<RuleBasedReportGenerator>.Instance, []);
        var request = new ReportRequest(
            IntegrationName: integration,
            Ecosystem: NpmEcosystem.Key,
            FromVersion: "1.0.0",
            ToVersion: "2.0.0",
            VersionChangelogs: [
                new VersionChangelog(
                    "2.0.0",
                    DateTime.UtcNow,
                    ["### Removed\n- The v1 endpoint\nStill just prose."],
                    null)
            ]);

        await generator.GenerateAsync(request, CancellationToken.None);

        var span = spans.SpanFor(integration);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("changelog.count")).IsEqualTo(1);
        await Assert.That(span.GetTagItem("changelog.lines_scanned")).IsEqualTo(2);
        await Assert.That(span.GetTagItem("changelog.lines_classified")).IsEqualTo(1);
        await Assert.That(span.GetTagItem("changelog.signal.section")).IsEqualTo(1);
        await Assert.That(span.GetTagItem("changelog.signal.breaking_marker")).IsEqualTo(0);
        await Assert.That(span.GetTagItem("changelog.signal.imperative")).IsEqualTo(0);
    }

    /// <summary>A skipped stub was still scanned, so a source that stops matching shows in the ratio.</summary>
    [Test]
    public async Task GenerateAsync_WithSkippedNotes_CountsTheirLinesAsScanned()
    {
        const string integration = "SkippedNotesSignalTestLib-unique";

        using var spans = new SpanCapture();

        var generator = new RuleBasedReportGenerator(NullLogger<RuleBasedReportGenerator>.Instance, []);
        var request = new ReportRequest(
            IntegrationName: integration,
            Ecosystem: NpmEcosystem.Key,
            FromVersion: "1.0.0",
            ToVersion: "1.1.0",
            VersionChangelogs: [
                new VersionChangelog(
                    "1.1.0",
                    DateTime.UtcNow,
                    ["See CHANGELOG.md for this release.", "### Removed\n- The v1 endpoint"],
                    null)
            ]);

        await generator.GenerateAsync(request, CancellationToken.None);

        var span = spans.SpanFor(integration);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("changelog.lines_scanned")).IsEqualTo(2);
        await Assert.That(span.GetTagItem("changelog.lines_classified")).IsEqualTo(1);
    }

    [Test]
    public async Task GenerateAsync_WithOnlyStubNotes_CountsEveryStubAsScanned()
    {
        const string integration = "OnlyStubsSignalTestLib-unique";

        using var spans = new SpanCapture();

        var generator = new RuleBasedReportGenerator(NullLogger<RuleBasedReportGenerator>.Instance, []);
        var request = new ReportRequest(
            IntegrationName: integration,
            Ecosystem: NpmEcosystem.Key,
            FromVersion: "1.0.0",
            ToVersion: "1.1.0",
            VersionChangelogs: [
                new VersionChangelog("1.1.0", DateTime.UtcNow, ["See CHANGELOG.md.", "Thanks to all contributors."], null)
            ]);

        await generator.GenerateAsync(request, CancellationToken.None);

        var span = spans.SpanFor(integration);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("changelog.lines_scanned")).IsEqualTo(2);
        await Assert.That(span.GetTagItem("changelog.lines_classified")).IsEqualTo(0);
    }

    /// <summary>Collects the spans this assembly's tests emit, for as long as it is held.</summary>
    /// <remarks>
    /// An ActivityListener is process-wide, so it also gets spans from tests running in parallel. That is
    /// why the queue is concurrent, and why a test looks its span up by a unique integration name instead
    /// of counting.
    /// </remarks>
    private sealed class SpanCapture : IDisposable
    {
        private readonly ConcurrentQueue<Activity> activities = new();
        private readonly ActivityListener listener;

        public SpanCapture()
        {
            listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == ReportingTelemetry.Name,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activities.Enqueue,
            };

            ActivitySource.AddActivityListener(listener);
        }

        public Activity? SpanFor(string integrationName) =>
            activities.FirstOrDefault(activity =>
                activity.OperationName == ReportingTelemetry.GenerateSpanName
                && activity.GetTagItem("integration.name")?.ToString() == integrationName);

        public void Dispose() => listener.Dispose();
    }
}
