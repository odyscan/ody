using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.ReleasePages.Tests;

public sealed class LinkedNotesReaderTests
{
    private const string History = """
        <!doctype html><title>Version History</title><main><h1>Version History</h1>
        <h3>2.4.0</h3><ul><li>Support .NET 9</li></ul>
        <h3>2.3.7</h3><ul><li>Fix a leak</li></ul></main>
        """;

    private static (LinkedNotesReader Reader, FakeHttpMessageHandler Handler) CreateReader()
    {
        var handler = new FakeHttpMessageHandler();
        var pages = new ReleasePageReader(
            new SingleClientHttpClientFactory(new HttpClient(handler)), new CapturingLogger<ReleasePageReader>(), TimeProvider.System);
        return (new LinkedNotesReader(pages), handler);
    }

    /// <summary>The whole value is the link, whatever its address says, or a sentence that points to the page.</summary>
    [Test]
    [Arguments("https://example.com/history")]
    [Arguments("See release notes at https://example.com/history")]
    public async Task ReadAsync_PageThatListsVersions_GivesTheVersionsSection(string notes)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/history", History);

        var linked = await reader.ReadAsync(notes, "2.4.0", CancellationToken.None);

        await Assert.That(linked).IsEqualTo(
            new LinkedNotes("### 2.4.0\n\n- Support .NET 9", "https://example.com/history"));
    }

    [Test]
    public async Task ReadAsync_PageWithoutTheVersion_GivesNothing()
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/history", History);

        await Assert.That(await reader.ReadAsync("https://example.com/history", "2.5.0", CancellationToken.None)).IsNull();
    }

    /// <summary>Every patch of 5.8 may link to the same article, which is about 5.8.0 only.</summary>
    [Test]
    [Arguments("Core v2 2.9.3 [2025 January 8]", "2.9.3", true)]
    [Arguments("Core v2 2.9.3 [2025 January 8]", "2.9.0", false)]
    [Arguments("Announcing Pkg 5.8", "5.8.0", true)]
    [Arguments("Announcing Pkg 5.8", "5.8.3", false)]
    [Arguments("Announcing Pkg 7", "7.0.0", true)]
    [Arguments("Announcing Pkg 7", "7.0.1", false)]
    [Arguments("Pkg 3.1.0-pre.2", "3.1.0-pre.2", true)]
    [Arguments("Pkg 3.1.0", "3.1.0-pre.2", false)]
    [Arguments("Announcing Pkg 3.1.0-pre.2!", "3.1.0-pre.2", true)]
    [Arguments("Pkg v3.1.0-pre.2: fast", "3.1.0-pre.2", true)]
    [Arguments("Pkg 3.1.0-pre.2", "3.1.0", false)]
    [Arguments("Pkg 3.1.0-rc1", "3.1.0", false)]
    [Arguments("Announcing Pkg 5.8 Beta", "5.8.0", false)]
    [Arguments("Pkg 9 Preview 8", "9.0.0", false)]
    [Arguments("Pkg 9 Preview 8", "8.0.0", false)]
    [Arguments("Core v2 2.9.3 [2025 January 8]", "8.0.0", false)]
    [Arguments("Pkg 6.1 now supports .NET 10", "6.1.0", true)]
    [Arguments("Pkg 6.1 now supports .NET 10", "10.0.0", false)]
    [Arguments("Upgrading from 5.0.0 to 6.0.0", "5.0.0", false)]
    [Arguments("Upgrading from 5.0.0 to 6.0.0", "6.0.0", false)]
    [Arguments("Pkg 3.1.0-pre.21", "3.1.0-pre.2", false)]
    public async Task ReadAsync_Article_CountsOnlyForTheVersionItNames(string title, string version, bool counts)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/post", $"<!doctype html><title>{title}</title><main><p>Fast</p></main>");

        var linked = await reader.ReadAsync("https://example.com/post", version, CancellationToken.None);

        await Assert.That(linked?.Text).IsEqualTo(counts ? "Fast" : null);
    }

    [Test]
    [Arguments("https://example.com/2025/pkg-5-8-2/", "5.8.2", true)]
    [Arguments("https://example.com/pkg-5-8-announcement", "5.8.0", true)]
    [Arguments("https://example.com/2025-12-07-pkg-5-8", "5.8.0", true)]
    [Arguments("https://example.com/2025/12/7/post", "7.0.0", false)]
    [Arguments("https://example.com/2025-12-post", "2025.12.0", false)]
    [Arguments("https://example.com/pkg-3.1.0-pre.2", "3.1.0", false)]
    [Arguments("https://example.com/pkg-5-8-beta", "5.8.0", false)]
    public async Task ReadAsync_ArticleAddress_NamesAVersionButNotADate(string url, string version, bool counts)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com", "<!doctype html><title>Blog</title><main><p>Fast</p></main>");

        var linked = await reader.ReadAsync(url, version, CancellationToken.None);

        await Assert.That(linked?.Text).IsEqualTo(counts ? "Fast" : null);
    }

    [Test]
    [Arguments("http://example.com/history")]
    [Arguments("https://github.com/owner/repo/releases")]
    [Arguments("https://user:hunter2@example.com/history")]
    [Arguments("- Support .NET 9, see https://example.com/history for the release notes")]
    [Arguments("Bug fixes")]
    public async Task ReadAsync_NoPageToRead_SendsNothing(string notes)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("/", History);

        await Assert.That(await reader.ReadAsync(notes, "2.4.0", CancellationToken.None)).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty();
    }

    [Test]
    public async Task ReadAsync_ArticleTitleNamesAPrerelease_IsNotReadForItsAddress()
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("pkg-5-8", "<!doctype html><title>Pkg 5.8 Beta</title><main><p>Fast</p></main>");

        await Assert.That(await reader.ReadAsync("https://example.com/pkg-5-8", "5.8.0", CancellationToken.None)).IsNull();
    }

    [Test]
    [Arguments("Fixes a crash. See https://example.com/history", true)]
    [Arguments("For the full release notes, please see:\nhttps://example.com/history", false)]
    [Arguments("[Release notes](https://example.com/history)", false)]
    public async Task ReadAsync_NotesThatSayMoreThanWhereToLook_StayAboveThePagesText(string notes, bool stay)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/history", History);

        var linked = await reader.ReadAsync(notes.Replace("/history", "/history?release"), "2.3.7", CancellationToken.None);

        var section = "### 2.3.7\n\n- Fix a leak";
        await Assert.That(linked?.Text).IsEqualTo(
            stay ? $"{notes.Replace("/history", "/history?release")}\n\n{section}" : section);
    }

    [Test]
    public async Task ReadAsync_HostThatIsDown_GivesNothingAndReportsTheGapEachTime()
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/history", HttpStatusCode.BadGateway, "");

        foreach (var version in (string[])["2.4.0", "2.3.7"])
        {
            var gaps = ReadGaps.Track();
            await Assert.That(await reader.ReadAsync("https://example.com/history", version, CancellationToken.None)).IsNull();
            await Assert.That(gaps.Any).IsTrue().Because("the second answer comes from the cache, and is just as incomplete");
        }
    }
}
