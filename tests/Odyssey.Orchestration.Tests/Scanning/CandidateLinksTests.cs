using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Tests.Scanning;

public sealed class CandidateLinksTests
{
    [Test]
    public async Task Of_PagesSourcesAndHomepage_ListsEachPageOnceInOrder()
    {
        var links = CandidateLinks.Of(
            ["https://example.test/changelog", "http://localhost/notes"],
            ["https://api.github.com/repos/test/repo/releases", "http://10.0.0.1/CHANGELOG.md"],
            "https://github.com/test/repo/releases/");

        await Assert.That(string.Join(' ', links)).IsEqualTo("https://example.test/changelog https://github.com/test/repo/releases");
    }

    [Test]
    public async Task NotesPages_ManyPages_KeepsTheFirstThreeOpenableOnes()
    {
        var pages = CandidateLinks.NotesPages(
            ["https://example.test/5", "", "https://example.test/5", "http://localhost/4", "https://example.test/3", "https://example.test/2", "https://example.test/1"]);

        await Assert.That(string.Join(' ', pages)).IsEqualTo("https://example.test/5 https://example.test/3 https://example.test/2");
    }

    [Test]
    [Arguments("https://example.test/notes", true)]
    [Arguments("http://example.test/notes", true)]
    [Arguments("http://169.254.169.254/latest/meta-data", false)]
    [Arguments("http://[::1]/", false)]
    [Arguments("http://localhost:8080/", false)]
    [Arguments("http://127.0.0.1./", false)]
    [Arguments("http://localhost./", false)]
    [Arguments("http://app.localhost/", false)]
    [Arguments("http://metadata.google.internal/", false)]
    [Arguments("http://printer.LOCAL/", false)]
    [Arguments("http://router.lan/", false)]
    [Arguments("http://nas.home.arpa/", false)]
    [Arguments("https://internal.example.test/", true)]
    [Arguments("https://user:secret@example.test/", false)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments("see the site", false)]
    [Arguments("", false)]
    public async Task Openable_KeepsOnlyWebLinksToANamedHost(string url, bool kept) =>
        await Assert.That(CandidateLinks.Openable(url)).IsEqualTo(kept ? url : string.Empty);
}
