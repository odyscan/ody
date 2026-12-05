using Odyssey.OpenCli.Commands.Scan;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class CapturingScanProgressReporterTests
{
    [Test]
    [Arguments("")]
    [Arguments("  ")]
    public async Task ReportFailed_WithABlankError_KeepsAFallbackMessage(string error)
    {
        var reporter = new CapturingScanProgressReporter();

        await reporter.ReportFailedAsync(Guid.NewGuid(), error);

        await Assert.That(reporter.HasFailed).IsTrue();
        await Assert.That(reporter.FailureMessage).IsEqualTo("Scan failed with no message");
    }

    [Test]
    public async Task ReportFailed_WithAnError_KeepsIt()
    {
        var reporter = new CapturingScanProgressReporter();

        await reporter.ReportFailedAsync(Guid.NewGuid(), "No usable sources");

        await Assert.That(reporter.FailureMessage).IsEqualTo("No usable sources");
    }

    [Test]
    public async Task ReportCompleted_LeavesNoFailure()
    {
        var reporter = new CapturingScanProgressReporter();

        await reporter.ReportCompletedAsync(Guid.NewGuid(), versionsFound: 1, reportsCreated: 0);

        await Assert.That(reporter.HasFailed).IsFalse();
    }
}
