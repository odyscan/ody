using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>Registry prose that links a GitHub changelog file has that file read, beside the prose.</summary>
public sealed class IntegrationScannerServiceLinkedChangelogTests
{
    private const string Link =
        "https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.16.0/src/OpenTelemetry.Extensions.Hosting/CHANGELOG.md";

    private static readonly VersionEnrichment Prose =
        new(ScanSourceType.NuGet, $"For detailed changes see: {Link}.", Kind: EnrichmentKind.RegistryMetadata);

    private static readonly VersionEnrichment Section =
        new(ScanSourceType.Changelog, "- Per-package change", "raw", EnrichmentKind.ChangelogSection);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IVersionEnricher _registry = Substitute.For<IVersionEnricher>();
    private readonly IVersionEnricher _changelog = Substitute.For<IVersionEnricher>();

    public IntegrationScannerServiceLinkedChangelogTests()
    {
        _registry.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Prose);
        _registrations.AddEnricher(ScanSourceType.NuGet, _registry);
        _registrations.AddEnricher(ScanSourceType.Changelog, _changelog);
    }

    [Test]
    public async Task ScanAsync_WhenRegistryProseLinksAChangelog_ReadsItAnonymouslyAheadOfTheProse()
    {
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == Link), "1.16.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Section);

        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([Section, Prose]);
        await _changelog.Received(1).EnrichVersionAsync(
            Arg.Is<SourceDescriptor>(d => d.Url == Link && d.Credential == AuthCredential.None),
            "1.16.0",
            Arg.Any<DateTime?>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WhenTheLinkedChangelogIsThePackagesOwn_LeavesOutTheWholeRepositorysNotes()
    {
        var own = Section with { Scope = NotesScope.PackageOnly };
        _registry.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == "Shared"), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.GitHubReleases, "Every package", Kind: EnrichmentKind.PublishedRelease) { Scope = NotesScope.WholeRepository });
        _changelog.EnrichVersionAsync(
                Arg.Is<SourceDescriptor>(d => d.Url == Link && d.PackageId == "Org.Pkg"), "1.16.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(own);

        var result = await Scan(packages: ["Org.Pkg", "Shared"], packageId: "Org.Pkg");

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([own, Prose]);
    }

    [Test]
    public async Task ScanAsync_WhenTheLinkedChangelogFails_KeepsTheProseAndWarns()
    {
        _changelog.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));
        var logger = new CapturingLogger<IntegrationScannerService>();

        var result = await Scan(logger);

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([Prose]);
        await Assert.That(result.Versions.Single().HasUnansweredSource).IsTrue();
        await Assert.That(result.Parked).IsEmpty();
        await Assert.That(logger.Warnings.Any(w => w.Contains("linked changelog"))).IsTrue();
    }

    [Test]
    public async Task ScanAsync_WhenTheProseLinksNothing_ReadsNoChangelog()
    {
        _registry.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Prose with { Text = "Bug fixes." });

        _ = await Scan();

        await _changelog.DidNotReceiveWithAnyArgs().EnrichVersionAsync(default!, default!, null, default);
    }

    [Test]
    public async Task ScanAsync_WhenTheRegistryNoteWasFetchedFromAGitHubMarkdownFile_KeepsOnlyItsSection()
    {
        var fetched = new VersionEnrichment(ScanSourceType.NuGet,
            "## 1.16.0\n- See https://github.com/o/r/blob/main/samples/Diagnostics.md", Link, EnrichmentKind.RegistryMetadata);
        _registry.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(fetched);
        _changelog.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == Link), "1.16.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Section);

        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([Section])
            .Because("the note is the whole file, so it holds every other version's changes too");
        await _changelog.Received(1).EnrichVersionAsync(
            Arg.Is<SourceDescriptor>(d => d.Url == Link && d.Credential == AuthCredential.None),
            "1.16.0",
            Arg.Any<DateTime?>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WhenTheFetchedFileHasNoSectionForTheVersion_KeepsTheNote()
    {
        var fetched = new VersionEnrichment(ScanSourceType.NuGet, "One version's notes.", Link, EnrichmentKind.RegistryMetadata);
        _registry.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(fetched);

        var result = await Scan();

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([fetched]);
    }

    [Test]
    [Arguments("https://example.com/o/r/blob/v1/CHANGELOG.md")]
    [Arguments("https://raw.githubusercontent.com/o/r/v1/CHANGELOG.md")]
    public async Task ScanAsync_WhenTheNoteWasFetchedFromAnotherUrl_ReadsNoChangelog(string url)
    {
        _registry.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.NuGet, $"## 1.16.0\n- See {Link}", url, EnrichmentKind.RegistryMetadata));

        _ = await Scan();

        await Assert.That(_changelog.ReceivedCalls()).IsEmpty()
            .Because("the fetched file's own links name other files, so they are not followed either");
    }

    [Test]
    public async Task ScanAsync_WhenTheLinkedChangelogKeepsFailing_StopsAskingAfterTwoVersions()
    {
        _changelog.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));
        var logger = new CapturingLogger<IntegrationScannerService>();

        var result = await Scan(logger, versions: ["1.16.0", "1.17.0", "1.18.0"]);

        await _changelog.ReceivedWithAnyArgs(2).EnrichVersionAsync(default!, default!, null, default);
        await Assert.That(result.Versions.Select(v => v.Enrichments.Single())).All().Satisfy(e => e.IsEqualTo(Prose));
        await Assert.That(result.Parked).IsEmpty()
            .Because("a failing linked file stops being asked like a parked source, but it is still no source");
        await Assert.That(logger.Warnings.Any(w => w.Contains("rest of this scan"))).IsTrue();
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotes_GetsItsLinkedChangelogToo()
    {
        _changelog.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Section);

        var result = await Scan(awaitingNotes: ["1.0.0"]);

        await Assert.That(result.RecoveredEnrichments["1.0.0"]).IsEquivalentTo([Section, Prose]);
    }

    [Test]
    public async Task ScanAsync_WithoutAChangelogEnricher_KeepsTheProse()
    {
        var registrations = new FakeScannerRegistrations();
        registrations.AddEnricher(ScanSourceType.NuGet, _registry);

        var result = await Scan(registrations: registrations);

        await Assert.That(result.Versions.Single().Enrichments).IsEquivalentTo([Prose]);
    }

    [Test]
    public async Task ScanAsync_WhenTwoRegistrySourcesLinkFiles_PrefersTheChangelogInEither()
    {
        var news = new VersionEnrichment(ScanSourceType.NuGet, "See https://github.com/o/r/blob/v1/NEWS.md", Kind: EnrichmentKind.RegistryMetadata);
        _registry.EnrichVersionAsync(Arg.Is<SourceDescriptor>(d => d.Url == "First"), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(news);
        _changelog.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Section);

        _ = await Scan(packages: ["First", "OpenTelemetry.Extensions.Hosting"]);

        var askedUrls = _changelog.ReceivedCalls().Select(call => ((SourceDescriptor)call.GetArguments()[0]!).Url);
        await Assert.That(askedUrls.Count(url => url == Link)).IsEqualTo(1)
            .Because("the CHANGELOG.md preference holds across every registry note, not only within the first one");
    }

    private Task<ScanResult> Scan(
        CapturingLogger<IntegrationScannerService>? logger = null,
        string[]? versions = null,
        string[]? awaitingNotes = null,
        string[]? packages = null,
        string? packageId = null,
        FakeScannerRegistrations? registrations = null)
    {
        registrations ??= _registrations;
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [.. (versions ?? ["1.16.0"]).Select(v => new VersionInfo(v, new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc)))],
                Enumerated: true));
        registrations.AddDetector(NuGetEcosystem.Key, detector);

        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.15.0",
            [.. (packages ?? ["OpenTelemetry.Extensions.Hosting"]).Select(p =>
                new ConfiguredSource(ScanSourceType.NuGet, p, packageId, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None })])
        {
            VersionsAwaitingNotes = (awaitingNotes ?? []).ToDictionary(v => v, _ => (DateTime?)new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc)),
        };

        return registrations.CreateScanner(logger, new FakeTimeProvider(new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero)))
            .ScanAsync(request, CancellationToken.None);
    }
}
