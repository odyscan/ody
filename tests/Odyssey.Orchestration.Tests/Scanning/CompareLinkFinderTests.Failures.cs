using System.Net;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed partial class CompareLinkFinderTests
{
    [Test]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    [Arguments(HttpStatusCode.GatewayTimeout)]
    public async Task FindAsync_CommitCannotBeChecked_SaysItCouldNotLook(HttpStatusCode page)
    {
        ServeTags("v2.0.0");
        _commits.ByVersion["1.0.0"] = OldCommit;
        _http.AddResponse("/compare/", page, string.Empty);

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0")).IsEqualTo(CompareLink.NotLookedUp);
    }

    [Test]
    [Arguments(HttpStatusCode.BadGateway, true)]
    [Arguments(HttpStatusCode.NotFound, false)]
    public async Task FindAsync_SecondReleasePageNotRead_SaysSoOnlyWhenItFailed(HttpStatusCode status, bool couldNotLook)
    {
        ServeTags("4.1.20.0", "4.1.27.0");
        ServeSharedReleases();
        _http.AddResponse(SecondPageUrl, status, string.Empty);

        var link = await FindAsync("AWSSDK.S3", "4.1.99.0", "4.1.100.2");

        await Assert.That(link).IsEqualTo(new CompareLink(string.Empty, couldNotLook));
    }

    [Test]
    public async Task FindAsync_TagListCutShort_SaysItCouldNotLook()
    {
        _http.AddResponse(TagsUrl, $"003d{NewCommit} refs/tags/v1.0.0\n003d{NewCommit} refs/tags/v2.0000");

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0")).IsEqualTo(CompareLink.NotLookedUp);
    }

    [Test]
    public async Task FindAsync_TagsFailButCommitsAreRecorded_LinksTheCommits()
    {
        _http.AddResponse(TagsUrl, HttpStatusCode.BadGateway, string.Empty);
        _http.AddResponse("/compare/", string.Empty);
        (_commits.ByVersion["1.0.0"], _commits.ByVersion["2.0.0"]) = (OldCommit, NewCommit);

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0"))
            .IsEqualTo(new CompareLink($"{Compare}{OldCommit}...{NewCommit}", CouldNotLook: false));
    }

    [Test]
    public async Task FindAsync_FirstRepositoryFails_LinksTheSecond()
    {
        _http.AddResponse(TagsUrl, HttpStatusCode.BadGateway, string.Empty);
        ServeTagsOf("owner/other", "v1.0.0", "v2.0.0");

        var link = await FindInAsync("owner/repo", "owner/other");

        await Assert.That(link).IsEqualTo(new CompareLink("https://github.com/owner/other/compare/v1.0.0...v2.0.0", CouldNotLook: false));
    }

    [Test]
    public async Task FindAsync_FirstRepositoryFailsAndTheSecondHasNoTags_SaysItCouldNotLook()
    {
        _http.AddResponse(TagsUrl, HttpStatusCode.BadGateway, string.Empty);
        ServeTagsOf("owner/other");

        await Assert.That(await FindInAsync("owner/repo", "owner/other")).IsEqualTo(CompareLink.NotLookedUp);
        await Assert.That(_commits.Asked).IsEquivalentTo(["1.0.0"]).Because("the registry's answer is the same for every repository");
    }

    [Test]
    [Arguments(HttpStatusCode.TooManyRequests)]
    [Arguments(HttpStatusCode.BadGateway)]
    public async Task FindAsync_GitHubDoesNotAnswer_SaysItCouldNotLook(HttpStatusCode status)
    {
        _http.AddResponse(TagsUrl, status, string.Empty);

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0")).IsEqualTo(CompareLink.NotLookedUp);
    }
}
