using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Discovery.KnownSources;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class KnownRepositoriesTests
{
    private static readonly GitHubRepo JQuery = new("jquery", "jquery");

    [Test]
    [Arguments("nuget", "jQuery", "jquery/jquery")]
    [Arguments("NuGet", "jquery", "jquery/jquery")]
    [Arguments("npm", "pdfjs-dist", "mozilla/pdf.js")]
    [Arguments("npm", "jQuery.Validation", null)]
    [Arguments("nuget", "Polly", null)]
    [Arguments("maven", "jQuery", null)]
    public async Task Of_Package_GivesItsListedRepository(string ecosystem, string package, string? repository) =>
        await Assert.That(KnownRepositories.Of(ecosystem, package)?.FullName).IsEqualTo(repository);

    [Test]
    public async Task All_EveryEcosystem_IsOneOdyReads() =>
        await Assert.That(KnownRepositories.All.Keys).IsEquivalentTo(["npm", "nuget"])
            .Because("an entry under a misspelled ecosystem would never be used");

    [Test]
    [Arguments("jquery/jquery", null, false)]
    [Arguments("JQuery/jQuery", null, false)]
    [Arguments("jquery/jquery", "3.0.0", true)]
    [Arguments("someone/else", null, true)]
    public async Task IsMissingFrom_SavedReleases_ComparesTheRepositoryAndItsFirstVersion(
        string repository, string? firstVersion, bool missing) =>
        await Assert.That(KnownRepositories.IsMissingFrom([Releases(repository, firstVersion)], JQuery)).IsEqualTo(missing);

    [Test]
    public async Task IsMissingFrom_NothingSaved_IsTrue() =>
        await Assert.That(KnownRepositories.IsMissingFrom([], JQuery)).IsTrue();

    [Test]
    public async Task IsMissingFrom_AnotherRepositorySavedToo_IsTrue() =>
        await Assert.That(KnownRepositories.IsMissingFrom([Releases("jquery/jquery", null), Releases("someone/else", null)], JQuery)).IsTrue()
            .Because("the other repository would keep giving notes");

    [Test]
    public async Task IsMissingFrom_ReleasesAndAFeed_IsFalse() =>
        await Assert.That(KnownRepositories.IsMissingFrom(
            [Releases("jquery/jquery", null), new(ScanSourceType.Rss, "https://blog.jquery.com/feed/", "RSS Feed", "", true)], JQuery)).IsFalse();

    [Test]
    public async Task IsMissingFrom_OnlyAChangelog_IsTrue() =>
        await Assert.That(KnownRepositories.IsMissingFrom(
            [new(ScanSourceType.Changelog, "https://raw.githubusercontent.com/jquery/jquery/HEAD/changelog.md", "changelog.md", "", true)], JQuery)).IsTrue();

    [Test]
    public async Task Parse_IdsThatDifferOnlyInCase_NamesTheFileAndThePackage() =>
        await Assert.That(() => KnownRepositories.Parse("""{ "nuget": { "jQuery": "jquery/jquery", "jquery": "jquery/jquery" } }"""))
            .Throws<FormatException>().WithMessageContaining("known-sources.json: jquery");

    [Test]
    [Arguments("""{ "npm": { "some-package": "https://github.com/some/repo" } }""")]
    [Arguments("""{ "npm": { "some-package": "some-repo" } }""")]
    [Arguments("""{ "npm": { "some-package": "" } }""")]
    [Arguments("""{ "npm": { "some-package": null } }""")]
    public async Task Parse_NotARepository_NamesThePackage(string json) =>
        await Assert.That(() => KnownRepositories.Parse(json)).Throws<FormatException>().WithMessageContaining("some-package");

    private static DiscoveredEnrichmentSource Releases(string repository, string? firstVersion) =>
        new(ScanSourceType.GitHubReleases, $"https://api.github.com/repos/{repository}/releases", "GitHub Releases", "", false)
        {
            FirstVersion = firstVersion,
        };
}
