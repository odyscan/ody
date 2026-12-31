using System.Collections.Concurrent;
using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A linked or packaged changelog that fails for a few seconds gets one wait per scan, as a source does.</summary>
public sealed class IntegrationScannerServiceFallbackRecoveryTests
{
    public enum Fallback
    {
        LinkedChangelog,
        PackageFile,
        PackageListing,
    }

    private const string Registry = "https://registry.npmjs.org/";

    private static readonly DateTimeOffset Start = new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly FakeTimeProvider _clock = new(Start) { SkipsWaits = true };
    private readonly ConcurrentQueue<string> _asked = new();

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatRecoversInFiveSeconds_GivesEveryVersionItsSection(Fallback fallback)
    {
        var result = await ScanAsync(fallback, versions: 20, () =>
        {
            if (_clock.GetUtcNow() < Start.AddSeconds(5))
                throw new TransientHttpRequestException("bad gateway");
        });

        await Assert.That(result.Versions.Where(v => !HasSection(v)).Select(v => v.VersionString)).IsEmpty();
        await Assert.That(result.Versions.Any(v => v.HasUnansweredSource)).IsFalse();
        await Assert.That(_clock.GetUtcNow() - Start).IsEqualTo(SourceRecovery.UnstatedWait);
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatStaysDown_CostsOneWaitAndFourRequests(Fallback fallback)
    {
        var result = await ScanAsync(fallback, versions: 20, () => throw new TransientHttpRequestException("bad gateway"));

        await Assert.That(_asked).Count().IsEqualTo(4);
        await Assert.That(_clock.GetUtcNow() - Start).IsEqualTo(SourceRecovery.UnstatedWait);
        await Assert.That(result.Versions.All(v => v.HasUnansweredSource)).IsTrue();
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatStatesALongWait_IsNotAskedAgain(Fallback fallback)
    {
        var result = await ScanAsync(
            fallback, versions: 20, () => throw new TransientHttpRequestException("busy", retryAfter: Start.AddMinutes(30)));

        await Assert.That(_asked).HasSingleItem();
        await Assert.That(_clock.GetUtcNow()).IsEqualTo(Start);
        await Assert.That(result.Versions.All(v => v.HasUnansweredSource)).IsTrue();
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatStatesALongWaitOnItsRetry_IsNotAskedAgain(Fallback fallback)
    {
        await ScanAsync(fallback, versions: 20, () => throw new TransientHttpRequestException(
            "busy", retryAfter: _asked.Count == 1 ? null : Start.AddMinutes(30)));

        await Assert.That(_asked).Count().IsEqualTo(2);
        await Assert.That(_clock.GetUtcNow() - Start).IsEqualTo(SourceRecovery.UnstatedWait);
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatStatesAShortWait_IsAskedAgainAfterIt(Fallback fallback)
    {
        var readyAt = Start.AddSeconds(8);

        var result = await ScanAsync(fallback, versions: 3, () =>
        {
            if (_clock.GetUtcNow() < readyAt)
                throw new TransientHttpRequestException("busy", retryAfter: readyAt);
        });

        await Assert.That(result.Versions.All(HasSection)).IsTrue();
        await Assert.That(_clock.GetUtcNow()).IsEqualTo(readyAt);
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatIsRefused_IsNotRetried(Fallback fallback)
    {
        await ScanAsync(fallback, versions: 20, () => throw new HttpRequestException("forbidden"));

        await Assert.That(_asked).IsEquivalentTo(["1.2.0", "1.2.1"]);
        await Assert.That(_clock.GetUtcNow()).IsEqualTo(Start);
    }

    [Test]
    public async Task ScanAsync_SeveralVersionsAreRetried_SaysSoOnce()
    {
        var logger = new CapturingLogger<IntegrationScannerService>();

        await ScanAsync(
            Fallback.LinkedChangelog, versions: 20, () => throw new TransientHttpRequestException("bad gateway"), logger);

        await Assert.That(logger.Infos.Where(m => m.Contains("retrying once"))).HasSingleItem();
    }

    [Test]
    [Arguments(Fallback.LinkedChangelog)]
    [Arguments(Fallback.PackageFile)]
    [Arguments(Fallback.PackageListing)]
    public async Task ScanAsync_AFallbackThatGoesDownWhileSeveralVersionsAreRead_StopsAfterTwoFailedRetries(Fallback fallback)
    {
        const int versions = 40;
        const int answeredFirst = 2;
        const int startedAfterTheFirstFailedRetry = 1;
        var failingTogether = new Gathering(EnrichmentRun.VersionsAtOnce);

        await ScanAsync(fallback, versions, async () =>
        {
            if (_asked.Count <= answeredFirst)
                return;
            await failingTogether.PassAsync();
            throw new TransientHttpRequestException("bad gateway");
        });

        await Assert.That(_asked).Count()
            .IsLessThanOrEqualTo(answeredFirst + EnrichmentRun.VersionsAtOnce + startedAfterTheFirstFailedRetry
                + FallbackReads.MaxFailedVersions)
            .Because("a version that is done makes room for one more, and the second failed retry ends the reads");
    }

    private static bool HasSection(VersionDelta version) =>
        version.Enrichments.Any(e => e.Kind == EnrichmentKind.ChangelogSection);

    private Task<ScanResult> ScanAsync(
        Fallback fallback, int versions, Action answer, CapturingLogger<IntegrationScannerService>? logger = null) =>
        ScanAsync(
            fallback,
            versions,
            () =>
            {
                answer();
                return Task.CompletedTask;
            },
            logger);

    private Task<ScanResult> ScanAsync(
        Fallback fallback, int versions, Func<Task> answer, CapturingLogger<IntegrationScannerService>? logger = null)
    {
        AddFallback(fallback, answer);

        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [.. Enumerable.Range(0, versions).Select(i => new VersionInfo($"1.2.{i}", Start.UtcDateTime.AddDays(i - versions)))],
                Enumerated: true));
        _registrations.AddDetector(NpmEcosystem.Key, detector);

        var request = new ScanRequest(Guid.NewGuid(), "rxjs", NpmEcosystem.Key, "1.1.0",
            [new ConfiguredSource(ScanSourceType.Npm, Registry, "rxjs", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None }]);
        return _registrations.CreateScanner(logger, _clock).ScanAsync(request, CancellationToken.None);
    }

    private void AddFallback(Fallback fallback, Func<Task> answer)
    {
        _registrations.AddEnricher(ScanSourceType.Changelog, EnricherGiving(async version =>
        {
            if (fallback != Fallback.PackageListing)
                await AskAsync(version, answer);
            return new VersionEnrichment(ScanSourceType.Changelog, "- A fix", "file", EnrichmentKind.ChangelogSection);
        }));

        if (fallback == Fallback.LinkedChangelog)
        {
            _registrations.AddEnricher(ScanSourceType.Npm, EnricherGiving(version => Task.FromResult(new VersionEnrichment(
                ScanSourceType.Npm, $"See https://github.com/o/r/blob/v{version}/CHANGELOG.md", Kind: EnrichmentKind.RegistryMetadata))));
            return;
        }

        var locator = Substitute.For<IPackageChangelogLocator>();
        locator.FindAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            var version = call.Arg<string>();
            if (fallback == Fallback.PackageListing)
                await AskAsync(version, answer);
            return (string?)$"https://cdn.jsdelivr.net/npm/rxjs@{version}/CHANGELOG.md";
        });
        _registrations.AddPackageChangelogLocator(ScanSourceType.Npm, locator);
    }

    private Task AskAsync(string version, Func<Task> answer)
    {
        _asked.Enqueue(version);
        return answer();
    }

    private static IVersionEnricher EnricherGiving(Func<string, Task<VersionEnrichment>> give)
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(async call => (VersionEnrichment?)await give(call.Arg<string>()));
        return enricher;
    }
}
