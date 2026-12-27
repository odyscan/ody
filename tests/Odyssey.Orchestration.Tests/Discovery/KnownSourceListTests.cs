using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Discovery.KnownSources;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class KnownSourceListTests
{
    private static readonly KnownSource JQuery = KnownSource.Parse("jquery/jquery")!;

    private static readonly KnownSource Highcharts = KnownSource.Parse("https://changelog.highcharts.com/")!;

    [Test]
    [Arguments("nuget", "jQuery", "jquery/jquery")]
    [Arguments("NuGet", "jquery", "jquery/jquery")]
    [Arguments("npm", "pdfjs-dist", "mozilla/pdf.js")]
    [Arguments("npm", "jQuery.Validation", null)]
    [Arguments("nuget", "Polly", null)]
    [Arguments("maven", "jQuery", null)]
    public async Task Of_Package_GivesItsListedRepository(string ecosystem, string package, string? repository) =>
        await Assert.That(KnownSourceList.Of(ecosystem, package)?.Repository?.FullName).IsEqualTo(repository);

    [Test]
    public async Task All_EveryEcosystem_IsOneOdyReads() =>
        await Assert.That(KnownSourceList.All.Keys).IsEquivalentTo(["npm", "nuget"])
            .Because("an entry under a misspelled ecosystem would never be used");

    [Test]
    [Arguments("jquery/jquery", null, false)]
    [Arguments("JQuery/jQuery", null, false)]
    [Arguments("jquery/jquery", "3.0.0", true)]
    [Arguments("someone/else", null, true)]
    public async Task IsMissingFrom_SavedReleases_ComparesTheRepositoryAndItsFirstVersion(
        string repository, string? firstVersion, bool missing) =>
        await Assert.That(JQuery.IsMissingFrom([Releases(repository, firstVersion)])).IsEqualTo(missing);

    [Test]
    public async Task IsMissingFrom_NothingSaved_IsTrue() =>
        await Assert.That(JQuery.IsMissingFrom([])).IsTrue();

    [Test]
    public async Task IsMissingFrom_AnotherRepositorySavedToo_IsTrue() =>
        await Assert.That(JQuery.IsMissingFrom([Releases("jquery/jquery", null), Releases("someone/else", null)])).IsTrue()
            .Because("the other repository would keep giving notes");

    [Test]
    public async Task IsMissingFrom_ReleasesAndAFeed_IsFalse() =>
        await Assert.That(JQuery.IsMissingFrom(
            [Releases("jquery/jquery", null), new(ScanSourceType.Rss, "https://blog.jquery.com/feed/", "RSS Feed", "", true)])).IsFalse();

    [Test]
    public async Task IsMissingFrom_OnlyAChangelog_IsTrue() =>
        await Assert.That(JQuery.IsMissingFrom(
            [new(ScanSourceType.Changelog, "https://raw.githubusercontent.com/jquery/jquery/HEAD/changelog.md", "changelog.md", "", true)])).IsTrue();

    [Test]
    public async Task Parse_IdsThatDifferOnlyInCase_NamesTheFileAndThePackage() =>
        await Assert.That(() => KnownSourceList.Parse("""{ "nuget": { "jQuery": "jquery/jquery", "jquery": "jquery/jquery" } }"""))
            .Throws<FormatException>().WithMessageContaining("known-sources.json: jquery");

    [Test]
    [Arguments("""{ "npm": { "some-package": "https://github.com/some/repo" } }""")]
    [Arguments("""{ "npm": { "some-package": "http://example.com/changelog" } }""")]
    [Arguments("""{ "npm": { "some-package": "https://EXAMPLE.com/changelog" } }""")]
    [Arguments("""{ "npm": { "some-package": "some-repo" } }""")]
    [Arguments("""{ "npm": { "some-package": "" } }""")]
    [Arguments("""{ "npm": { "some-package": null } }""")]
    [Arguments("""{ "npm": { "some-package": 5 } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog" } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "some/repo", "otherProducts": ["Some Maps"] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": [] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": [" "] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": [null] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": ["Some Three Words"] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": ["Chart.js Maps"] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "otherProducts": ["Maps", "maps"] } } }""")]
    [Arguments("""{ "npm": { "some-package": { "page": "https://example.com/changelog", "products": ["Some Maps"] } } }""")]
    public async Task Parse_InvalidEntry_NamesThePackage(string json) =>
        await Assert.That(() => KnownSourceList.Parse(json)).Throws<FormatException>().WithMessageContaining("some-package");

    [Test]
    public async Task Parse_MisspelledProperty_SaysWhichOne() =>
        await Assert.That(() => KnownSourceList.Parse(
                """{ "npm": { "some-package": { "page": "https://example.com/changelog", "products": ["Some Maps"] } } }"""))
            .Throws<FormatException>().WithMessageContaining("'products'");

    [Test]
    public async Task Parse_TwoPackagesWithOnePage_NamesThePage() =>
        await Assert.That(() => KnownSourceList.Parse(
                """{ "npm": { "a": "https://example.com/changelog" }, "nuget": { "b": "https://example.com/changelog" } }"""))
            .Throws<FormatException>().WithMessageContaining("https://example.com/changelog");

    [Test]
    public async Task Of_PackageWithAPage_GivesThePageAsAChangelog()
    {
        var listed = KnownSourceList.Of("npm", "highcharts");

        await Assert.That(listed!.Page).IsEqualTo(Highcharts.Page);
        await Assert.That(listed.Repository).IsNull();
        await Assert.That(listed.Page!.Type).IsEqualTo(ScanSourceType.Changelog);
        await Assert.That(listed.OtherProducts).IsEquivalentTo(["Highcharts Stock", "Highcharts Maps", "Highcharts Gantt"]);
    }

    [Test]
    public async Task IsMissingFrom_ListedPage_IgnoresTheRepositoriesSavedBesideIt()
    {
        var releases = Releases("highcharts/highcharts-dist", null);

        await Assert.That(Highcharts.IsMissingFrom([releases])).IsTrue();
        await Assert.That(Highcharts.IsMissingFrom([releases, Highcharts.Page!])).IsFalse();
    }

    private static DiscoveredEnrichmentSource Releases(string repository, string? firstVersion) =>
        new(ScanSourceType.GitHubReleases, $"https://api.github.com/repos/{repository}/releases", "GitHub Releases", "", false)
        {
            FirstVersion = firstVersion,
        };
}
