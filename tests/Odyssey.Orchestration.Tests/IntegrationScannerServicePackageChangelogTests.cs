using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A version no source gave a changelog section is read from the changelog its published package ships.</summary>
public sealed class IntegrationScannerServicePackageChangelogTests
{
    private const string PackageFile = "https://cdn.jsdelivr.net/npm/rxjs@7.8.2/CHANGELOG.md";
    private const string Registry = "https://registry.npmjs.org/";

    private static readonly VersionEnrichment PackageSection =
        new(ScanSourceType.Changelog, "- From the package", PackageFile, EnrichmentKind.ChangelogSection);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IPackageChangelogLocator _locator = Substitute.For<IPackageChangelogLocator>();
    private readonly IVersionEnricher _changelog = Substitute.For<IVersionEnricher>();

    public IntegrationScannerServicePackageChangelogTests()
    {
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(PackageFile);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == PackageFile), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(PackageSection);
        _registrations.AddPackageChangelogLocator(ScanSourceType.Npm, _locator);
        _registrations.AddEnricher(ScanSourceType.Changelog, _changelog);
    }

    [Test]
    public async Task ScanAsync_WhenNoSourceHasASection_ReadsThePackagesChangelogAnonymously()
    {
        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([PackageSection]);
        await _locator.Received(1).FindAsync(
            Arg.Is<SourceDescriptor>(d => d.Url == Registry && d.PackageId == "rxjs"), "7.8.2", Arg.Any<CancellationToken>());
        await _changelog.Received(1).EnrichVersionAsync(
            Arg.Is<SourceDescriptor>(d => d.Url == PackageFile && d.Credential == AuthCredential.None),
            "7.8.2",
            Arg.Any<DateTime?>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WhenTheRepositoryChangelogHasASection_DoesNotLookInThePackage()
    {
        var repoSection = new VersionEnrichment(ScanSourceType.Changelog, "- From the repository", "repo", EnrichmentKind.ChangelogSection);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == "https://github.com/o/r"), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(repoSection);

        var result = await Scan(withRepositoryChangelog: true);

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([repoSection]);
        await Assert.That(_locator.ReceivedCalls()).IsEmpty();
    }

    [Test]
    [Arguments(EnrichmentKind.Unspecified)]
    [Arguments(EnrichmentKind.RegistryMetadata)]
    public async Task ScanAsync_WhenTheVersionHasOnlyWeakNotes_ReadsThePackagesChangelogToo(EnrichmentKind kind)
    {
        var weak = new VersionEnrichment(ScanSourceType.Changelog, "See the website.", "repo", kind);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == "https://github.com/o/r"), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(weak);

        var result = await Scan(withRepositoryChangelog: true);

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([PackageSection, weak]);
    }

    [Test]
    public async Task ScanAsync_WhenThePackageShipsNoChangelog_LeavesTheVersionWithoutNotes()
    {
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((string?)null);

        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEmpty();
        await Assert.That(result.Versions.Single().HasUnansweredSource).IsFalse();
        await Assert.That(_changelog.ReceivedCalls()).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotes_GetsThePackagesChangelogToo()
    {
        _changelog.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "7.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(PackageSection);

        var result = await Scan(awaitingNotes: ["7.0.0"]);

        await Assert.That(result.RecoveredEnrichments["7.0.0"]).IsEquivalentTo([PackageSection]);
    }

    [Test]
    public async Task ScanAsync_WhenTheLookupKeepsFailing_StopsAfterTwoVersionsAndWarns()
    {
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));
        var logger = new CapturingLogger<IntegrationScannerService>();

        var result = await Scan(logger, versions: ["7.8.0", "7.8.1", "7.8.2"]);

        await _locator.ReceivedWithAnyArgs(2).FindAsync(default!, default!, default);
        await Assert.That(result.Versions).Count().IsEqualTo(3);
        await Assert.That(result.Versions.All(v => v.HasUnansweredSource)).IsTrue()
            .Because("the last version was skipped, so its changelog went unread too");
        await Assert.That(result.Parked).IsEmpty();
        await Assert.That(logger.Warnings.Any(w => w.Contains("rest of this scan"))).IsTrue();
    }

    [Test]
    public async Task ScanAsync_WhenTheLookupKeepsFailing_AVersionWithItsOwnSectionMissedNothing()
    {
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == "https://github.com/o/r"), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "- From the repository", "repo", EnrichmentKind.ChangelogSection));

        var result = await Scan(versions: ["7.8.0", "7.8.1", "7.8.2"], withRepositoryChangelog: true);

        await Assert.That(result.Versions.Select(v => v.HasUnansweredSource)).IsEquivalentTo([true, true, false]);
    }

    [Test]
    public async Task ScanAsync_PackageReadWithACredential_IsNotLookedUp()
    {
        var result = await Scan(registryCredential: new AuthCredential("t", CredentialScheme.BearerToken));

        await Assert.That(result.Versions.Single().Enrichments).IsEmpty();
        await Assert.That(_locator.ReceivedCalls()).IsEmpty()
            .Because("a private scoped package lives on registry.npmjs.org too, and its name must not reach jsDelivr");
    }

    [Test]
    public async Task ScanAsync_WhenThePackageFileHasNoSection_TriesTheNextRegistrySource()
    {
        const string otherFile = "https://cdn.jsdelivr.net/npm/rxjs-compat@7.8.2/CHANGELOG.md";
        var otherSection = new VersionEnrichment(ScanSourceType.Changelog, "- From rxjs-compat", otherFile, EnrichmentKind.ChangelogSection);
        _locator.FindAsync(Arg.Is<SourceDescriptor>(d => d.PackageId == "rxjs-compat"), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(otherFile);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == PackageFile), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns((VersionEnrichment?)null);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == otherFile), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(otherSection);

        var result = await Scan(otherPackage: "rxjs-compat");

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([otherSection]);
    }

    [Test]
    public async Task ScanAsync_WhenOnlyThePackageFileFails_RetriesTheFileWithoutLookingItUpAgain()
    {
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == PackageFile), "7.8.2", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new TransientHttpRequestException("bad gateway"), _ => PackageSection);

        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([PackageSection]);
        await _locator.ReceivedWithAnyArgs(1).FindAsync(default!, default!, default);
    }

    [Test]
    public async Task ScanAsync_WhenTheFirstPackagesLookupFails_DoesNotTryTheNextRegistrySource()
    {
        _locator.FindAsync(Arg.Is<SourceDescriptor>(d => d.PackageId == "rxjs"), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));

        var result = await Scan(otherPackage: "rxjs-compat");

        await Assert.That(result.Versions.Single().Enrichments).IsEmpty()
            .Because("the package that failed may have the version's own section");
        await Assert.That(result.Versions.Single().HasUnansweredSource).IsTrue();
        await _locator.DidNotReceive().FindAsync(
            Arg.Is<SourceDescriptor>(d => d.PackageId == "rxjs-compat"), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WhenManyVersionsShipNoChangelog_StopsLookingAtTheLimit()
    {
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((string?)null);
        string[] versions = [.. Enumerable.Range(0, PackageChangelogReader.MaxLookupsWithoutChangelog + 5).Select(i => $"1.0.{i}")];

        await Scan(versions: versions);

        await _locator.ReceivedWithAnyArgs(PackageChangelogReader.MaxLookupsWithoutChangelog).FindAsync(default!, default!, default);
    }

    [Test]
    public async Task ScanAsync_ManyVersionsShipAChangelog_LooksUpSeveralAtOnce()
    {
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = 0;
        var gathered = true;
        _locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Is<string>(v => v != "1.0.0" && v != "1.0.1"), Arg.Any<CancellationToken>())
            .Returns(_ => FindOnceTwoWaitAsync());

        await Scan(versions: ["1.0.0", "1.0.1", "1.0.2", "1.0.3"]);

        await Assert.That(gathered).IsTrue().Because("each lookup waits for the other, so one at a time would time out");

        async Task<string?> FindOnceTwoWaitAsync()
        {
            if (Interlocked.Increment(ref waiting) >= 2)
                secondStarted.TrySetResult();
            if (await Task.WhenAny(secondStarted.Task, Task.Delay(TimeSpan.FromSeconds(5))) != secondStarted.Task)
                gathered = false;
            return PackageFile;
        }
    }

    private Task<ScanResult> Scan(
        CapturingLogger<IntegrationScannerService>? logger = null,
        string[]? versions = null,
        string[]? awaitingNotes = null,
        bool withRepositoryChangelog = false,
        AuthCredential? registryCredential = null,
        string? otherPackage = null)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [.. (versions ?? ["7.8.2"]).Select(v => new VersionInfo(v, new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc)))],
                Enumerated: true));
        _registrations.AddDetector(NpmEcosystem.Key, detector);

        List<ConfiguredSource> sources =
            [new(ScanSourceType.Npm, Registry, "rxjs", Ecosystem: NpmEcosystem.Key) { Credential = registryCredential ?? AuthCredential.None }];
        if (otherPackage is not null)
            sources.Add(new ConfiguredSource(ScanSourceType.Npm, Registry, otherPackage, Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None });
        if (withRepositoryChangelog)
            sources.Add(new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/o/r") { Credential = AuthCredential.None });

        var request = new ScanRequest(Guid.NewGuid(), "rxjs", NpmEcosystem.Key, "6.4.0", sources)
        {
            VersionsAwaitingNotes = (awaitingNotes ?? []).ToDictionary(v => v, _ => (DateTime?)new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc)),
        };

        return _registrations.CreateScanner(logger, new FakeTimeProvider(new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero)) { SkipsWaits = true })
            .ScanAsync(request, CancellationToken.None);
    }
}
