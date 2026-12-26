using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MigrationGuideLookupTests : IDisposable
{
    private const string Blob = "https://github.com/owner/repo/blob/HEAD/";

    private readonly LocalReportWriterFixture _fixture = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private string[] _paths = ["UPGRADING-16.md", "UPGRADING-17.md", "UPGRADING.md"];
    private string _tree = "https://api.github.com/repos/owner/repo/git/trees/HEAD";
    private bool _down;
    private CountdownEvent? _holdUntilAskedTwice;
    private readonly StubHandler _github;

    public MigrationGuideLookupTests() => _github = new StubHandler(Answer);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (_holdUntilAskedTwice is { } asked)
        {
            asked.Signal();
            asked.Wait(TimeSpan.FromSeconds(1));
        }

        if (_down)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        return request.RequestUri!.AbsoluteUri == _tree
            ? new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"tree":[""" + string.Join(',', _paths.Select(p => $$"""{"path":"{{p}}","type":"blob","sha":"0"}""")) + "]}"),
            }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    public void Dispose()
    {
        _github.Dispose();
        _fixture.Dispose();
    }

    private MigrationGuideLookup Lookup()
    {
        var token = new AmbientGitHubTokenReader(
            NullLogger.Instance, name => name == "GITHUB_TOKEN" ? "tok" : null, _ => Task.FromResult<string?>(null));
        var finder = new MigrationGuideFinder(
            new SingleClientHttpClientFactory(new HttpClient(_github)), NullLogger<MigrationGuideFinder>.Instance);
        return new MigrationGuideLookup(_fixture.LocalStore, new MigrationGuideStore(_fixture.Connection), finder, token, _clock);
    }

    private Task<InventoryEntry> PackageAsync(string? releasesUrl = "https://api.github.com/repos/owner/repo/releases") =>
        PackageFromAsync(releasesUrl is null ? [] : [releasesUrl]);

    private async Task<InventoryEntry> PackageFromAsync(params string[] releasesUrls)
    {
        var entry = await _fixture.SeedAsync("npm", "next", "15.0.0", "package.json");
        if (releasesUrls.Length > 0)
        {
            await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
                entry.Id,
                [.. releasesUrls.Select(url => new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, url, "GitHub Releases", "", false))],
                _clock.GetUtcNow().UtcDateTime, CancellationToken.None);
        }

        return entry;
    }

    private static VersionDelta[] To(string version, string notes = "") =>
        [new(version, DateTime.MinValue, [new VersionEnrichment(ScanSourceType.GitHubReleases, notes)], Metadata: null)];

    [Test]
    [Arguments("15.4.0", "17.1.0", new[] { 16, 17 })]
    [Arguments("v16.0.0", "17.0.0", new[] { 17 })]
    [Arguments("17.0.0", "17.2.0", new int[0])]
    [Arguments("1.0.0", "20261221.0.0", new int[0])]
    public async Task ForAsync_ShowsTheGuideOfEachMajorCrossed(string from, string to, int[] majors)
    {
        var package = await PackageAsync();

        var (guides, _) = await Lookup().ForAsync(package, from, To(to), online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Major)).IsEquivalentTo(majors.Select(m => (int?)m));
        await Assert.That(_github.SendCount).IsEqualTo(majors.Length == 0 ? 0 : 1)
            .Because("a report that crosses no major looks up no guide");
    }

    [Test]
    public async Task ForAsync_PackagesOfOneRepositoryAtOnce_ListsItOnce()
    {
        var package = await PackageAsync();
        var lookup = Lookup();
        using var secondRequest = new CountdownEvent(2);
        _holdUntilAskedTwice = secondRequest;

        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(
            () => lookup.ForAsync(package, "15.0.0", To("17.0.0"), online: true, CancellationToken.None))));

        await Assert.That(_github.SendCount).IsEqualTo(1);
    }

    [Test]
    public async Task ForAsync_PackageMoved_ListsItsCurrentRepository()
    {
        var package = await _fixture.SeedAsync("npm", "next", "15.0.0", "package.json");
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            package.Id,
            [
                new(ScanSourceType.GitHubReleases, "https://api.github.com/repos/before/repo/releases", "GitHub Releases", "", false) { EndVersion = "16.0.0" },
                new(ScanSourceType.GitHubReleases, "https://api.github.com/repos/owner/repo/releases", "GitHub Releases", "", false) { FirstVersion = "16.0.0" },
            ],
            _clock.GetUtcNow().UtcDateTime, CancellationToken.None);

        var (guides, _) = await Lookup().ForAsync(package, "15.0.0", To("16.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Major)).IsEquivalentTo([(int?)16]);
    }

    [Test]
    public async Task ForAsync_NoGuideNamesACrossedMajor_ShowsTheOneThatNamesNone()
    {
        var package = await PackageAsync();

        var (guides, _) = await Lookup().ForAsync(package, "17.0.0", To("18.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(null, Blob + "UPGRADING.md")]);
    }

    [Test]
    public async Task ForAsync_KeptListing_IsListedAgainOnlyForAMissingMajorADayLater()
    {
        var package = await PackageAsync();
        await Lookup().ForAsync(package, "15.0.0", To("17.0.0"), online: true, CancellationToken.None);

        await Lookup().ForAsync(package, "16.0.0", To("17.0.0"), online: true, CancellationToken.None);
        var (_, freshUnread) = await Lookup().ForAsync(package, "17.0.0", To("18.0.0"), online: true, CancellationToken.None);
        await Assert.That(freshUnread).IsFalse();
        await Assert.That(_github.SendCount).IsEqualTo(1)
            .Because("the stored listing names 17's guide, and was taken less than a day ago");

        _paths = [.. _paths, "UPGRADING-18.md"];
        _clock.Advance(TimeSpan.FromDays(1));
        var (_, staleUnread) = await Lookup().ForAsync(package, "17.0.0", To("18.0.0"), online: false, CancellationToken.None);
        await Assert.That(staleUnread).IsTrue().Because("18's guide may be newer than the kept listing");
        var (guides, _) = await Lookup().ForAsync(package, "17.0.0", To("18.0.0"), online: true, CancellationToken.None);

        await Assert.That(_github.SendCount).IsEqualTo(2);
        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(18, Blob + "UPGRADING-18.md")]);
    }

    [Test]
    public async Task ForAsync_GitHubFails_KeepsNothingAndWaitsBeforeAskingAgain()
    {
        var package = await PackageAsync();
        var lookup = Lookup();
        _down = true;

        var (_, failed) = await lookup.ForAsync(package, "15.0.0", To("17.0.0"), online: true, CancellationToken.None);
        var failedSends = _github.SendCount;
        var (_, waiting) = await lookup.ForAsync(package, "16.0.0", To("17.0.0"), online: true, CancellationToken.None);
        await Assert.That(failed).IsTrue();
        await Assert.That(waiting).IsTrue();
        await Assert.That(_github.SendCount).IsEqualTo(failedSends)
            .Because("other packages from a rate-limited repository must not ask it again in the same run");

        _down = false;
        _clock.Advance(TimeSpan.FromMinutes(10));
        var (guides, couldNotLook) = await lookup.ForAsync(package, "16.0.0", To("17.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(17, Blob + "UPGRADING-17.md")])
            .Because("a failed lookup is not kept as finding none");
        await Assert.That(couldNotLook).IsFalse();
    }

    [Test]
    public async Task ForAsync_ListingAgainFails_ShowsTheKeptGuides()
    {
        var package = await PackageAsync();
        await Lookup().ForAsync(package, "15.0.0", To("17.0.0"), online: true, CancellationToken.None);
        _clock.Advance(TimeSpan.FromDays(1));
        _down = true;

        var (guides, couldNotLook) = await Lookup().ForAsync(package, "15.0.0", To("18.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Major)).IsEquivalentTo([(int?)16, 17]);
        await Assert.That(couldNotLook).IsTrue();
    }

    [Test]
    [Arguments(true, null)]
    [Arguments(false, "https://api.github.com/repos/owner/repo/releases")]
    public async Task ForAsync_NoRepositoryOrOffline_SendsNothing(bool online, string? releasesUrl)
    {
        var package = await PackageAsync(releasesUrl);

        var (guides, couldNotLook) = await Lookup().ForAsync(package, "15.0.0", To("17.0.0"), online, CancellationToken.None);

        await Assert.That(guides).IsEmpty();
        await Assert.That(couldNotLook).IsEqualTo(!online)
            .Because("a package without a repository has nowhere to look, but offline a guide may be missed");
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ForAsync_EveryMajorHasAKnownGuide_SendsNothing(bool online)
    {
        var package = await PackageAsync("https://api.github.com/repos/angular/angular/releases");

        var (guides, _) = await Lookup().ForAsync(package, "16.0.0", To("18.0.0"), online, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Url)).IsEquivalentTo(
        [
            "https://angular.dev/update-guide?v=16.0-17.0&l=3",
            "https://angular.dev/update-guide?v=17.0-18.0&l=3",
        ]);
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }

    [Test]
    public async Task ForAsync_SomeMajorsHaveAKnownGuide_TakesOnlyTheOthersFromTheRepository()
    {
        _tree = "https://api.github.com/repos/angular/angular/git/trees/HEAD";
        _paths = ["UPGRADING-22.md", "UPGRADING-23.md", "UPGRADING.md"];
        var package = await PackageAsync("https://api.github.com/repos/angular/angular/releases");

        var (guides, _) = await Lookup().ForAsync(package, "21.0.0", To("23.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Url)).IsEquivalentTo(
        [
            "https://angular.dev/update-guide?v=21.0-22.0&l=3",
            "https://github.com/angular/angular/blob/HEAD/UPGRADING-23.md",
        ]);
    }

    [Test]
    public async Task ForAsync_DotnetReleaseNotesRepositoryListedFirst_UsesTheRepositoryThePackageIsBuiltIn()
    {
        var package = await PackageFromAsync(
            "https://api.github.com/repos/dotnet/core/releases", "https://api.github.com/repos/dotnet/efcore/releases");

        var (guides, _) = await Lookup().ForAsync(package, "9.0.0", To("10.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo(
            [new MigrationGuide(10, "https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/breaking-changes")]);
    }

    [Test]
    public async Task ForAsync_OnlyTheDotnetReleaseNotesRepository_SendsNothing()
    {
        var package = await PackageAsync("https://api.github.com/repos/dotnet/core/releases");

        var (guides, _) = await Lookup().ForAsync(package, "9.0.0", To("10.0.0"), online: true, CancellationToken.None);

        await Assert.That(guides).IsEmpty();
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }

    [Test]
    public async Task ForAsync_OfflineAndSomeMajorsHaveAKnownGuide_ShowsTheKnownOnes()
    {
        var package = await PackageAsync("https://api.github.com/repos/angular/angular/releases");

        var (guides, _) = await Lookup().ForAsync(package, "21.0.0", To("23.0.0"), online: false, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo(
            [new MigrationGuide(22, "https://angular.dev/update-guide?v=21.0-22.0&l=3")]);
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }

    [Test]
    [Arguments(true, "https://api.github.com/repos/owner/repo/releases")]
    [Arguments(false, "https://api.github.com/repos/owner/repo/releases")]
    [Arguments(true, null)]
    public async Task ForAsync_ReleaseNotesLinkTheGuide_ShowsItAndSendsNothing(bool online, string? releasesUrl)
    {
        var package = await PackageAsync(releasesUrl);
        var versions = To("16.0.0", "[upgrade guide](https://example.com/upgrade)");

        var (guides, _) = await Lookup().ForAsync(package, "15.0.0", versions, online, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(16, "https://example.com/upgrade")]);
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }

    [Test]
    public async Task ForAsync_ReleaseNotesLinkOneMajor_TakesTheOtherFromTheRepositoryInOrder()
    {
        var package = await PackageAsync();
        var versions = To("17.0.0", "[upgrade guide](https://example.com/upgrade)");

        var (guides, _) = await Lookup().ForAsync(package, "15.0.0", versions, online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Url)).IsEquivalentTo(
            [Blob + "UPGRADING-16.md", "https://example.com/upgrade"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ForAsync_KnownGuideAndALinkedOne_ShowsTheKnownOne()
    {
        var package = await PackageAsync("https://api.github.com/repos/angular/angular/releases");
        var versions = To("22.0.0", "[upgrade guide](https://example.com/upgrade)");

        var (guides, _) = await Lookup().ForAsync(package, "21.0.0", versions, online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo(
            [new MigrationGuide(22, "https://angular.dev/update-guide?v=21.0-22.0&l=3")]);
    }
}
