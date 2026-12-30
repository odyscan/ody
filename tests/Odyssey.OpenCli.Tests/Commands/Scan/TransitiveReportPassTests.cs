using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class TransitiveReportPassTests : IDisposable
{
    private const string PublicNpm = "https://registry.npmjs.org/";

    private readonly TempWorkspace _temp;
    private readonly ChangeReportStore _reports;
    private readonly AdvisoryStore _advisories;
    private readonly TransitiveReportPass _pass;

    public TransitiveReportPassTests()
    {
        _temp = TempWorkspace.Create("odyssey-transitive-pass");
        var connection = new SqliteWorkspaceConnection(_temp.Workspace);
        _reports = new ChangeReportStore(connection);
        _advisories = new AdvisoryStore(connection);
        _pass = new TransitiveReportPass(
            _reports,
            new OsvAdvisoryGate(
                new PersistedAdvisoryProvider(_advisories, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance),
                BuiltInEcosystems.Facts),
            BuiltInEcosystems.Facts,
            NullLogger<TransitiveReportPass>.Instance);
    }

    public void Dispose() => _temp.Dispose();

    private static TransitivePackageRecord Package(string identifier, string version, string feed = PublicNpm) =>
        new("npm", identifier, version, ["web/package-lock.json"], feed);

    private static TransitivePackageRecord NuGet(string identifier) =>
        new("nuget", identifier, "8.0.0", ["App/packages.lock.json"], "https://api.nuget.org/v3/index.json");

    private static ChangeReportRecord StoredReport(string identifier) => ChangeReportRecord.OnCurrentVersion(
        integrationId: null, "nuget", identifier, "8.0.0",
        new CurrentVersionContent("vulnerable", Severity.High, ["App/packages.lock.json"], [Advisory("GHSA-high", "HIGH")]));

    private static SecurityAdvisory Advisory(string id, string severity) =>
        new(id, severity, null, "Prototype pollution.", "1.2.6", $"https://osv.dev/{id}");

    private Task CheckedAsync(TransitivePackageRecord package, params SecurityAdvisory[] advisories) =>
        _advisories.UpsertSetsAsync(
            [new AdvisorySetRecord(package.Ecosystem, package.Identifier, package.Version, advisories)],
            DateTime.UtcNow,
            CancellationToken.None);

    private Task<TransitiveScanResult> RunAsync(
        IReadOnlyList<TransitivePackageRecord> packages, bool checkAdvisories = true, DiscoveryFilter? scope = null) =>
        _pass.RunAsync(packages, scope ?? DiscoveryFilter.None, checkAdvisories, CancellationToken.None);

    [Test]
    public async Task RunAsync_AVulnerablePair_WritesATransitiveReportGradedByItsAdvisories()
    {
        var minimist = Package("minimist", "1.2.5");
        await CheckedAsync(minimist, Advisory("GHSA-low", "LOW"), Advisory("GHSA-crit", "CRITICAL"));

        var result = await RunAsync([minimist]);

        var report = (await _reports.ListAsync(CancellationToken.None)).Single();
        await Assert.That(report.IsTransitive).IsTrue();
        await Assert.That((report.Identifier, report.FromVersion, report.ToVersion)).IsEqualTo(("minimist", "1.2.5", "1.2.5"));
        await Assert.That(report.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(report.Content.ManifestPaths).IsEquivalentTo(["web/package-lock.json"]);
        await Assert.That(report.Content.SecurityAdvisories.Select(a => a.Id)).IsEquivalentTo(["GHSA-low", "GHSA-crit"]);
        await Assert.That(result).IsEqualTo(new TransitiveScanResult(Checked: 1, Vulnerable: 1, Written: 1, NotChecked: 0, PrivateFeed: 0));
    }

    [Test]
    public async Task RunAsync_AVulnerableDeclaredVersion_WritesAReportOnTheManifestsAndRetiresItOnceGone()
    {
        var declared = Package("minimist", "1.2.5") with { Files = ["b/package.json"] };
        await CheckedAsync(declared, Advisory("GHSA-crit", "CRITICAL"));

        await RunAsync([declared]);

        var report = (await _reports.ListAsync(CancellationToken.None)).Single();
        await Assert.That(report.IsTransitive).IsFalse().Because("a manifest declares the version");
        await Assert.That(report.Content.ManifestPaths).IsEquivalentTo(["b/package.json"]);
        await Assert.That(report.Content.Report.Summary).DoesNotContain("through another dependency");

        await RunAsync([]);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RunAsync_ANuGetNameInAnotherLetterCase_KeepsItsReport(bool checkAdvisories)
    {
        await CheckedAsync(NuGet("System.Text.Json"), Advisory("GHSA-high", "HIGH"));
        await RunAsync([NuGet("System.Text.Json")]);

        await CheckedAsync(NuGet("system.text.json"), Advisory("GHSA-high", "HIGH"));
        var result = await RunAsync([NuGet("system.text.json")], checkAdvisories);

        var report = (await _reports.ListAsync(CancellationToken.None)).Single();
        await Assert.That(report.Identifier).IsEqualTo("System.Text.Json");
        await Assert.That(result.Written).IsEqualTo(0).Because("the package had its report already");
    }

    [Test]
    public async Task RunAsync_ANuGetNameInAnotherLetterCaseThatIsCleanNow_RetiresTheReport()
    {
        await CheckedAsync(NuGet("System.Text.Json"), Advisory("GHSA-high", "HIGH"));
        await RunAsync([NuGet("System.Text.Json")]);

        await CheckedAsync(NuGet("system.text.json"));
        await RunAsync([NuGet("system.text.json")]);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task RunAsync_TwoStoredSpellingsOfOnePackage_KeepsOneReport()
    {
        await _reports.UpsertAsync([StoredReport("System.Text.Json"), StoredReport("system.text.json")], [], CancellationToken.None);

        await RunAsync([NuGet("System.Text.Json")], checkAdvisories: false);

        await Assert.That((await _reports.ListAsync(CancellationToken.None)).Select(r => r.Identifier))
            .IsEquivalentTo(["System.Text.Json"]);
    }

    [Test]
    public async Task RunAsync_AnNpmNameInAnotherLetterCase_IsAnotherPackage()
    {
        await CheckedAsync(Package("JSONStream", "1.0.3"), Advisory("GHSA-high", "HIGH"));
        await RunAsync([Package("JSONStream", "1.0.3")]);

        await RunAsync([Package("jsonstream", "1.0.3")], checkAdvisories: false);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task RunAsync_ACleanPair_WritesNothing()
    {
        var debug = Package("debug", "4.3.4");
        await CheckedAsync(debug);

        var result = await RunAsync([debug]);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
        await Assert.That(result).IsEqualTo(new TransitiveScanResult(Checked: 1, Vulnerable: 0, Written: 0, NotChecked: 0, PrivateFeed: 0));
    }

    [Test]
    public async Task RunAsync_AWithdrawnAdvisory_RetiresTheReport()
    {
        var minimist = Package("minimist", "1.2.5");
        await CheckedAsync(minimist, Advisory("GHSA-crit", "CRITICAL"));
        await RunAsync([minimist]);

        await CheckedAsync(minimist);
        await RunAsync([minimist]);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task RunAsync_APairTheLockNoLongerResolves_RetiresItsReport()
    {
        var old = Package("minimist", "1.2.5");
        await CheckedAsync(old, Advisory("GHSA-crit", "CRITICAL"));
        await RunAsync([old]);
        var fixedVersion = Package("minimist", "1.2.8");
        await CheckedAsync(fixedVersion);

        await RunAsync([fixedVersion]);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty()
            .Because("`npm update minimist` moved the lock to a fixed release, so the old version's report goes");
    }

    [Test]
    public async Task RunAsync_Scoped_LeavesReportsOutsideTheScope()
    {
        var minimist = Package("minimist", "1.2.5");
        await CheckedAsync(minimist, Advisory("GHSA-crit", "CRITICAL"));
        await RunAsync([minimist]);

        await RunAsync([], scope: new DiscoveryFilter([], "debug"));

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RunAsync_APrivateFeedPair_IsNotCheckedAndSaysWhy()
    {
        var result = await RunAsync([Package("@acme/internal", "2.0.0", "https://npm.acme.internal/")]);

        await Assert.That(result).IsEqualTo(new TransitiveScanResult(Checked: 0, Vulnerable: 0, Written: 0, NotChecked: 1, PrivateFeed: 1));
    }

    [Test]
    public async Task RunAsync_ACheckThatCouldNotRun_KeepsTheReportItStatedBefore()
    {
        var minimist = Package("minimist", "1.2.5");
        await CheckedAsync(minimist, Advisory("GHSA-crit", "CRITICAL"));
        await RunAsync([minimist]);

        var result = await RunAsync([minimist], checkAdvisories: false);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).Count().IsEqualTo(1)
            .Because("an offline (--no-enrichment) check is unavailable, never clean, so the finding stands");
        await Assert.That(result).IsEqualTo(new TransitiveScanResult(Checked: 0, Vulnerable: 0, Written: 0, NotChecked: 1, PrivateFeed: 0));
    }
}
