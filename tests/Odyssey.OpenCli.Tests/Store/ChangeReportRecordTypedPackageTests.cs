using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class ChangeReportRecordTypedPackageTests
{
    [Test]
    [Arguments("npm", "lodash")]
    [Arguments("npm", "@angular/core")]
    [Arguments("nuget", "Microsoft.Extensions.Http")]
    public async Task TypedPackage_AnOrdinaryName_IsThePackage(string ecosystem, string identifier)
    {
        await Assert.That(Record(ecosystem, identifier).TypedPackage).IsEqualTo($"{ecosystem}:{identifier}");
    }

    [Test]
    [Arguments("x; echo hi")]
    [Arguments("x$(echo hi)")]
    [Arguments("x`echo hi`")]
    [Arguments("x|y")]
    [Arguments("x'y")]
    [Arguments("a b")]
    [Arguments("x&y")]
    [Arguments("x>y")]
    [Arguments("x$HOME")]
    [Arguments("x\ny")]
    [Arguments("x\n")]
    [Arguments("-g")]
    [Arguments("--global")]
    public async Task TypedPackage_ANameAShellWouldNotReadAsOneWord_IsNull(string identifier)
    {
        await Assert.That(Record("npm", identifier).TypedPackage).IsNull();
    }

    private static ChangeReportRecord Record(string ecosystem, string identifier) =>
        Row(
            ecosystem, identifier, "1.0.0", "2.0.0",
            new ChangeReportContent(
                DateTime.UnixEpoch,
                new ChangeReportResult("", Severity.Low, new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                []));
}
