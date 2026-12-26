using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class MigrationGuideSearchTests
{
    private const string Blob = "https://github.com/owner/repo/blob/HEAD/";
    private static readonly GitHubRepo Repository = new("owner", "repo");
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    private static MigrationGuideSearch Search(string from, string to, GitHubRepo? repository, string notes = "") =>
        MigrationGuideSearch.For(
            "next", repository, from,
            [new VersionDelta(to, DateTime.MinValue, [new VersionEnrichment(ScanSourceType.GitHubReleases, notes)], Metadata: null)]);

    private static KeptMigrationGuides Kept(TimeSpan age, params int?[] majors) =>
        new(Now - age, new MigrationGuideListing([.. majors.Select(m => new MigrationGuide(m, $"{Blob}UPGRADING-{m}.md"))], []));

    [Test]
    [Arguments("1.9.0", "2.0.0", true)]
    [Arguments("v1.0.0", "V2.0.0", true)]
    [Arguments("1.0.0", "2.0.0-rc.1", true)]
    [Arguments("1+build", "2", true)]
    [Arguments("998.0.0", "999.0.0", true)]
    [Arguments("999.0.0", "1000.0.0", false)]
    [Arguments("2.0.0", "1.0.0", false)]
    [Arguments("latest", "2.0.0", false)]
    [Arguments("", "2.0.0", false)]
    public async Task CrossesAMajor_ReadsTheMajorOfEachVersion(string from, string to, bool crosses) =>
        await Assert.That(MigrationGuideSearch.CrossesAMajor(from, to)).IsEqualTo(crosses);

    [Test]
    [Arguments("15.0.0", "17.0.0", true)]
    [Arguments("17.0.0", "17.2.0", false)]
    public async Task NeedsRepository_OnlyForAMajorWithNoGuideYet(string from, string to, bool needed)
    {
        await Assert.That(Search(from, to, Repository).NeedsRepository).IsEqualTo(needed);
        await Assert.That(Search(from, to, repository: null).NeedsRepository).IsFalse()
            .Because("a package without a repository has nowhere to look");
        await Assert.That(Search("15.0.0", "16.0.0", Repository, "[upgrade guide](https://example.com/up)").NeedsRepository).IsFalse();
    }

    [Test]
    [Arguments(17, 23, true)]
    [Arguments(17, 24, true)]
    [Arguments(16, 23, true)]
    [Arguments(16, 24, false)]
    public async Task IsAnsweredBy_AMissingMajor_IsLookedForAgainADayLater(int guideFor, int hoursOld, bool answered)
    {
        var search = Search("16.0.0", "17.0.0", Repository);

        await Assert.That(search.IsAnsweredBy(Kept(TimeSpan.FromHours(hoursOld), guideFor), Now)).IsEqualTo(answered);
        await Assert.That(search.IsAnsweredBy(kept: null, Now)).IsFalse();
    }

    [Test]
    public async Task Answer_TakesFromTheRepositoryOnlyTheMajorsStillMissing()
    {
        var search = Search("15.0.0", "17.0.0", Repository, "[upgrade guide](https://example.com/up)");

        var answer = search.Answer(Kept(TimeSpan.Zero, 15, 16, 17, null), couldNotLook: false);

        await Assert.That(answer.Guides.Select(g => g.Url)).IsEquivalentTo([$"{Blob}UPGRADING-16.md", "https://example.com/up"]);
    }

    [Test]
    [Arguments(17, false, true)]
    [Arguments(null, false, false)]
    [Arguments(null, true, true)]
    public async Task Answer_MayNameAMajor_WhenAGuideDoesOrOneMayBeMissed(int? major, bool couldNotLook, bool mayName)
    {
        var answer = Search("16.0.0", "17.0.0", Repository).Answer(Kept(TimeSpan.Zero, major), couldNotLook);

        await Assert.That(answer.MayNameAMajor).IsEqualTo(mayName);
    }

    [Test]
    public async Task RepositoryOf_PassesOverDotnetsReleaseNotes()
    {
        var repository = MigrationGuideSearch.RepositoryOf(
        [
            (ScanSourceType.Changelog, "https://github.com/other/repo/blob/HEAD/CHANGELOG.md"),
            (ScanSourceType.GitHubReleases, "https://api.github.com/repos/dotnet/core/releases"),
            (ScanSourceType.GitHubReleases, "https://api.github.com/repos/dotnet/efcore/releases"),
        ]);

        await Assert.That(repository!.FullName).IsEqualTo("dotnet/efcore");
    }
}
