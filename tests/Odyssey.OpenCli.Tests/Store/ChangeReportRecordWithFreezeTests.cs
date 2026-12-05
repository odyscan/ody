using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class ChangeReportRecordWithFreezeTests
{
    private static readonly ChangeReportRecord Row = ChangeReportRecord.OnCurrentVersion(
        Guid.NewGuid(), "nuget", "Polly", "8.4.0", new("summary", Severity.Low, [], []));

    [Test]
    public async Task WithFreeze_Suppressed_SaysNoAdvisory()
    {
        var row = Row.WithFreeze(suppressed: true, advisoryUnavailable: false);

        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(row.FreezeNote).IsEqualTo("no security advisory — held out of routine update reports");
    }

    [Test]
    public async Task WithFreeze_SuppressedUnchecked_SaysNotVulnChecked()
    {
        var row = Row.WithFreeze(suppressed: true, advisoryUnavailable: true);

        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(row.FreezeNote)
            .IsEqualTo("advisory check unavailable — not vuln-checked; held out of routine update reports");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WithFreeze_NotSuppressed_ClearsTheNote(bool advisoryUnavailable)
    {
        var held = Row.WithFreeze(suppressed: true, advisoryUnavailable: true);

        var row = held.WithFreeze(suppressed: false, advisoryUnavailable);

        await Assert.That(row.IsSuppressed).IsFalse();
        await Assert.That(row.FreezeNote).IsEmpty();
    }
}
