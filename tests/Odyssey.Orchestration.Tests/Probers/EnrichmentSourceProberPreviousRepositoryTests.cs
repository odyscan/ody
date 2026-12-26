using System.Net;
using Odyssey.Abstractions.Scanner;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

/// <summary>The repository a package moved from is a source for the versions before the move, and only for those.</summary>
public sealed class EnrichmentSourceProberPreviousRepositoryTests
{
    private const string Previous = "https://github.com/old/lib";
    private const string First = "https://github.com/first/lib";
    private const string CurrentReleases = "https://api.github.com/repos/owner/repo/releases";
    private const string PreviousReleases = "https://api.github.com/repos/old/lib/releases";

    [Test]
    public async Task ProbeAsync_PackageMoved_ThePreviousRepositoryEndsWhereTheCurrentOneStarts()
    {
        var mock = Pages(Previous);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/old/lib/HEAD/CHANGELOG.md").Respond(HttpStatusCode.OK);

        var ranges = await RangesAsync(mock, Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", Previous) });

        await Assert.That(ranges).IsEquivalentTo(
        [
            (CurrentReleases, "2.0.0", null),
            (PreviousReleases, null, "2.0.0"),
            ("https://raw.githubusercontent.com/old/lib/HEAD/CHANGELOG.md", (string?)null, (string?)"2.0.0"),
        ]);
    }

    [Test]
    public async Task ProbeAsync_PackageMovedTwice_ThePreviousRepositoryHasBothEnds()
    {
        var ranges = await RangesAsync(Pages(Previous, First), Repo(GitHubProjectUrl) with
        {
            Start = new SourceStart("3.0.0", Previous) { PreviousStart = new SourceStart("2.0.0", First) },
        });

        await Assert.That(ranges).IsEquivalentTo(
            [(CurrentReleases, (string?)"3.0.0", (string?)null), (PreviousReleases, "2.0.0", "3.0.0")])
            .Because("only one move is followed, and the versions before the first must not read the previous repository");
    }

    [Test]
    public async Task ProbeAsync_RepositoryRenamedAfterAMove_ThePreviousRepositoryIsTheOneBeforeTheRename()
    {
        const string oldName = "https://github.com/owner/old-name";
        var mock = Pages(Previous);
        mock.When(HttpMethod.Head, oldName).Respond(_ => Redirect(GitHubProjectUrl));

        var ranges = await RangesAsync(mock, Repo(GitHubProjectUrl) with
        {
            Start = new SourceStart("3.0.0", oldName) { PreviousStart = new SourceStart("2.0.0", Previous) },
        });

        await Assert.That(ranges).IsEquivalentTo(
            [(CurrentReleases, (string?)"2.0.0", (string?)null), (PreviousReleases, null, "2.0.0")]);
    }

    [Test]
    public async Task ProbeAsync_PreviousRepositoryIsGone_IsLeftOut()
    {
        var ranges = await RangesAsync(Pages(), Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", Previous) });

        await Assert.That(ranges).IsEquivalentTo([(CurrentReleases, (string?)"2.0.0", (string?)null)]);
    }

    [Test]
    public async Task ProbeAsync_HomepageStillNamesThePreviousRepository_ItEndsAtTheMoveToo()
    {
        var ranges = await RangesAsync(
            Pages(Previous), Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", Previous) }, Page(Previous));

        await Assert.That(ranges).IsEquivalentTo(
            [(CurrentReleases, (string?)"2.0.0", (string?)null), (PreviousReleases, null, "2.0.0")]);
    }

    [Test]
    public async Task ProbeAsync_PreviousRepositoryIsAnOldNameOfACurrentOne_TheCurrentOneKeepsEveryVersion()
    {
        const string site = "https://github.com/owner/site";
        const string oldName = "https://github.com/owner/old-name";
        var mock = Pages(site);
        mock.When(HttpMethod.Head, oldName).Respond(_ => Redirect(GitHubProjectUrl));
        var start = new SourceStart("2.0.0", oldName);

        var ranges = await RangesAsync(mock, Repo(GitHubProjectUrl) with { Start = start }, Page(site) with { Start = start });

        await Assert.That(ranges).IsEquivalentTo(
            [(CurrentReleases, (string?)null, (string?)null), ("https://api.github.com/repos/owner/site/releases", "2.0.0", null)])
            .Because("the newest version names both repositories, so neither is one the package moved from");
    }

    [Test]
    public async Task ProbeAsync_OnlyTheHomepageNamesThePreviousFolder_ItsChangelogIsSearchedThere()
    {
        var mock = Pages(Previous);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/old/lib/HEAD/packages/cli/CHANGELOG.md").Respond(HttpStatusCode.OK);

        var ranges = await RangesAsync(
            mock,
            Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", Previous) },
            Page($"{Previous}/tree/HEAD/packages/cli"));

        await Assert.That(ranges).Contains(("https://github.com/old/lib/blob/HEAD/packages/cli/CHANGELOG.md", null, "2.0.0"));
    }

    [Test]
    public async Task ProbeAsync_PreviousUrlNamesAFolder_ItsChangelogIsSearchedThere()
    {
        var mock = Pages(Previous);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/old/lib/HEAD/packages/cli/CHANGELOG.md").Respond(HttpStatusCode.OK);

        var ranges = await RangesAsync(
            mock, Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", $"{Previous}/tree/HEAD/packages/cli") });

        await Assert.That(ranges).Contains(("https://github.com/old/lib/blob/HEAD/packages/cli/CHANGELOG.md", null, "2.0.0"));
    }

    private static async Task<IEnumerable<(string Url, string? FirstVersion, string? EndVersion)>> RangesAsync(
        MockHttpMessageHandler mock, params UrlCandidate[] candidates)
    {
        var sources = await CreateProber(mock).ProbeAsync(Hint(candidates), CancellationToken.None);
        return sources.Select(s => (s.Url, s.FirstVersion, s.EndVersion));
    }

    /// <summary>GitHub with the current repository and <paramref name="others"/>, none with a changelog.</summary>
    private static MockHttpMessageHandler Pages(params string[] others)
    {
        var mock = CaseSensitiveRepoWithFiles();
        foreach (var page in others.Prepend(GitHubProjectUrl))
            mock.When(HttpMethod.Head, page).Respond(HttpStatusCode.OK);
        return mock;
    }
}
