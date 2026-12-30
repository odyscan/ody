using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

/// <summary>The scan summary's transitive lines: each reason a package went unchecked is named.</summary>
public sealed class ScanTransitiveWriterTests
{
    private static string TextFor(TransitiveScanSummary transitive)
    {
        var sw = new StringWriter();
        ScanTextWriter.Write(OutputContext.Text(sw), new ScanOutcome("/repo", [], [], PrunedReports: 0, transitive));
        return sw.ToString();
    }

    [Test]
    public async Task UnavailableLookups_AreCountedApartFromPrivateFeeds()
    {
        var text = TextFor(new TransitiveScanSummary(
            new TransitiveScanResult(Checked: 1, Vulnerable: 0, Written: 0, NotChecked: 5, PrivateFeed: 2), []));

        await Assert.That(text).Contains("2 transitive or other declared version(s) on a private feed not checked for advisories");
        await Assert.That(text).Contains("advisory check unavailable — 3 transitive or other declared version(s) not checked");
    }

    [Test]
    public async Task NoNuGetLockFile_PointsAtRestorePackagesWithLockFile()
    {
        var text = TextFor(new TransitiveScanSummary(TransitiveScanResult.None, ["nuget"]));

        await Assert.That(text).Contains("no lock file for nuget");
        await Assert.That(text).Contains("RestorePackagesWithLockFile");
    }

    [Test]
    public async Task NoNpmLockFile_GetsNoNuGetHint()
    {
        var text = TextFor(new TransitiveScanSummary(TransitiveScanResult.None, ["npm"]));

        await Assert.That(text).Contains("no lock file for npm");
        await Assert.That(text).DoesNotContain("RestorePackagesWithLockFile");
    }
}
