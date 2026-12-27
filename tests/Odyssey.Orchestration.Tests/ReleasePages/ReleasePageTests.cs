namespace Odyssey.Orchestration.ReleasePages.Tests;

public sealed class ReleasePageTests
{
    private static ReleasePage Parse(string body, string title = "", string url = "https://example.com/blog/post") =>
        ReleasePage.Parse(new Uri(url), $"<!doctype html><html><head><title>{title}</title></head><body>{body}</body></html>");

    [Test]
    public async Task Parse_Article_KeepsItsTextAsMarkdownWithoutThePageAroundIt()
    {
        var page = Parse("""
            <nav>Menu</nav>
            <article><p>Read next</p></article>
            <article>
              <h1>Announcing  <code>Pkg</code>
                 5.8</h1>
              <p>It is <strong>fast</strong>,
                 see <a href="/docs">the docs</a> or <a href="javascript:run()">run</a>.</p>
              <ul><li><p>First <code>--flag</code></p><ul><li>Nested</li></ul></li><li>Second</li></ul>
              <ol><li>Step</li></ol>
              <pre><code>const a = 1;
            # not a heading</code></pre>
              <table><tr><th>Old</th><th>New</th></tr><tr><td>a</td><td>b</td></tr></table>
              <script>track()</script><aside>Share</aside>
            </article>
            <footer>Legal</footer>
            """);

        await Assert.That(page.Text).IsEqualTo("""
            # Announcing Pkg 5.8

            It is **fast**, see [the docs](https://example.com/docs) or run.

            - First `--flag`
              - Nested
            - Second

            1. Step

            ```
            const a = 1;
            # not a heading
            ```

            | Old | New |
            | a | b |
            """);
    }

    [Test]
    public async Task Parse_BoldLabelAndCallout_AreASectionAndPlainText()
    {
        var page = Parse("""
            <h2>16.0.0</h2>
            <p><strong>Breaking Changes:</strong></p><ul><li>Dropped Node 18</li></ul>
            <p><strong>Read this first.</strong></p>
            <h5>Important</h5><p>Upgrade Node.</p>
            """);

        await Assert.That(page.Text).IsEqualTo("""
            ## 16.0.0

            ###### Breaking Changes:

            - Dropped Node 18

            **Read this first.**

            Upgrade Node.
            """);
    }

    [Test]
    [Arguments("<h2>5.8.0<br>June 2025</h2>", "## 5.8.0 June 2025")]
    [Arguments("<h2><svg><title>Link</title></svg>5.8.0</h2>", "## 5.8.0")]
    [Arguments("<h2>Support for F#</h2>", "## Support for F#")]
    [Arguments("<h2>5.8.0<a href='#x'>#</a></h2>", "## 5.8.0")]
    [Arguments("<a href='/v5'><h2>5.0.0</h2><p>Notes</p></a>", "## 5.0.0\n\nNotes")]
    [Arguments("<details><summary> <span>Upgrade notes</span> </summary><ul><li>Use b</li></ul></details>", "###### Upgrade notes\n\n- Use b")]
    [Arguments("<details><summary><h2>5.8.0</h2></summary><h3>Fixes</h3><p>Fast</p></details>", "## 5.8.0\n\n### Fixes\n\nFast")]
    [Arguments("<p>Use <code>a`b</code></p>", "Use ``a`b``")]
    [Arguments("<ul><li>Done. <p>Next</p></li></ul>", "- Done.\nNext")]
    public async Task Parse_AwkwardMarkup_KeepsItReadable(string body, string expected) =>
        await Assert.That(Parse(body).Text).IsEqualTo(expected);

    [Test]
    [Arguments("<main><p>Notes</p><div id='comments'><p>First!</p></div></main>")]
    [Arguments("<article><p>Notes</p><section class='post comment-list'><p>First!</p></section></article>")]
    [Arguments("<article><p>Notes</p><article><p>Me</p></article></article>")]
    [Arguments("<article><h6></h6><article><p>Notes</p></article></article>")]
    public async Task Parse_PageWithReaderComments_LeavesThemOut(string body) =>
        await Assert.That(Parse(body).Text).IsEqualTo("Notes");

    [Test]
    public async Task Parse_SmallPageThatWouldGrowHuge_GivesNothing()
    {
        var url = $"https://example.com/{new string('a', 2_000)}";

        await Assert.That(Parse(string.Concat(Enumerable.Repeat("<a href=#>x</a>", 10_000)), url: url).Text).IsEmpty();
    }

    [Test]
    [Arguments("<main><p>Notes</p></main><p>Other</p>")]
    [Arguments("<nav>Menu</nav><p>Notes</p>")]
    public async Task Parse_NoArticle_FallsBackToTheMainPartOrTheBody(string body) =>
        await Assert.That(Parse(body).Text).IsEqualTo("Notes");

    [Test]
    public async Task Parse_VeryDeepPage_DoesNotOverflowTheStack()
    {
        var deep = string.Concat(Enumerable.Repeat("<div>", 90_000));

        await Assert.That(Parse($"<p>Notes</p>{deep}x").Text).IsEqualTo("Notes");
    }

    [Test]
    [Arguments("5.0.0", "## NUnit 5.0.0 - Sept 27, 2026\n\n### Enhancements\n\n- Faster")]
    [Arguments("4.6.1", "## NUnit 4.6.1 - May 18, 2026\n\nFixes 4.6.0.")]
    [Arguments("4.6.0", null)]
    public async Task SectionOf_PageOfManyVersions_GivesOnlyTheVersionsOwn(string version, string? expected)
    {
        var page = Parse("""
            <article><h1>Framework Release</h1>
            <h2>NUnit 5.0.0 - Sept 27, 2026</h2><h3>Enhancements</h3><ul><li>Faster</li></ul>
            <h2>NUnit 4.6.1 - May 18, 2026</h2><p>Fixes 4.6.0.</p>
            <h2>Older releases</h2><p>See the archive.</p></article>
            """, title: "4.6 release notes");

        await Assert.That(page.SectionOf(version)).IsEqualTo(expected);
        await Assert.That(page.IsArticleAbout(version)).IsFalse().Because("a page that lists versions is never taken whole");
    }

    [Test]
    [Arguments("Chart Maps", "5.0.0", "## Chart Maps v5.0.0\n\nMaps 5")]
    [Arguments("chart maps", "5.0", "## Chart Maps v5.0.0\n\nMaps 5")]
    [Arguments("Chart", "5.0.0", "## Chart v5.0.0\n\nCore 5")]
    [Arguments("Chart Maps", "4.0.0", null)]
    [Arguments("Chart Map", "5.0.0", null)]
    public async Task SectionOf_Product_GivesTheSectionUnderItsWholeName(string product, string version, string? expected)
    {
        var page = Parse("""
            <h2>Chart v5.0.0</h2><p>Core 5</p><h2>Chart Maps v5.0.0</h2><p>Maps 5</p>
            <h2>Chart v4.0.0</h2><p>Core 4</p><h2>Chart Maps for v4.0.0</h2><p>Not a version</p>
            """);

        await Assert.That(page.SectionOf(version, product)).IsEqualTo(expected);
    }

    [Test]
    public async Task MainSectionOf_OneWordProductFirst_SkipsIt()
    {
        var page = Parse("<h2>Maps v5.0.0</h2><p>Maps 5</p><h2>Chart v5.0.0</h2><p>Core 5</p><h2>Chart v4.0.0</h2><p>Core 4</p>");

        await Assert.That(page.MainSectionOf("5.0.0", ["maps"])).IsEqualTo("## Chart v5.0.0\n\nCore 5");
    }

    /// <summary>A parser copies every open formatting element into each new paragraph.</summary>
    [Test]
    public async Task Parse_UnclosedFormattingBeforeManyParagraphs_StaysSmall()
    {
        var html = "<p>" + string.Concat(Enumerable.Range(0, 1_000).Select(i => $"<b a={i}>"))
            + string.Concat(Enumerable.Repeat("<p>x", 3_000));

        await Assert.That(AllocatedMegabytes(() => Parse(html))).IsLessThan(50);
    }

    [Test]
    public async Task Parse_UnclosedLinkWithManyAttributes_StaysSmall()
    {
        var html = $"<p><a {string.Join(' ', Enumerable.Range(0, 5_000).Select(i => $"a{i}=1"))}>"
            + string.Concat(Enumerable.Repeat("<p>x", 2_000));

        await Assert.That(AllocatedMegabytes(() => Parse(html))).IsLessThan(50);
    }

    [Test]
    public async Task Parse_ManyEmptyItemsInDeepLists_StopsAtTheLimit()
    {
        var html = string.Concat(Enumerable.Repeat("<ul><li>", 190)) + string.Concat(Enumerable.Repeat("<li>", 90_000));
        var length = -1;

        var allocated = AllocatedMegabytes(() => length = Parse(html).Text.Length);

        await Assert.That(length).IsEqualTo(0);
        await Assert.That(allocated).IsLessThan(60);
    }

    [Test]
    public async Task Parse_MoreElementsThanAnyRealPage_Refuses() =>
        await Assert.That(() => Parse(string.Concat(Enumerable.Repeat("<p>x", 200_000)))).Throws<InvalidDataException>();

    private static long AllocatedMegabytes(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / 1_000_000;
    }

    [Test]
    public async Task SectionOf_CodeWithAHashLine_ReadsOnPastIt()
    {
        var page = Parse("<h2>5.0.0</h2><pre># install\nnpm i</pre><h3>Breaking changes</h3><p>All.</p><h2>4.0.0</h2>");

        await Assert.That(page.SectionOf("5.0.0")).EndsWith("### Breaking changes\n\nAll.");
    }

    [Test]
    public async Task IsArticleAbout_HeadingsThatNameOtherProducts_StillAnArticle()
    {
        var page = Parse("<h2>Node.js 22.0</h2><p>a</p><h2>Angular 19.0</h2><p>b</p>", "Pkg 5.8");

        await Assert.That(page.IsArticleAbout("5.8.0")).IsTrue();
    }

    [Test]
    public async Task SectionOf_HeadingWithAnAnchorMark_StillNamesItsVersion()
    {
        var page = Parse("<h2>16.7.0<a href='#16-7-0'>​</a></h2><p>New</p><h2>16.6.0<a href='#16-6-0'>¶</a></h2><p>Old</p>");

        await Assert.That(page.SectionOf("16.6.0")).IsEqualTo("## 16.6.0\n\nOld");
    }

    [Test]
    [Arguments("5.8.2", "Announcing TypeScript 5.8", "https://example.com/post", true)]
    [Arguments("5.8.2", "Announcement", "https://example.com/announcing-typescript-5-8/", true)]
    [Arguments("5.8.2-rc", "Announcing TypeScript 5.8 RC", "https://example.com/post", true)]
    [Arguments("7.0.0", "Pkg 7 is here", "https://example.com/post", true)]
    [Arguments("7.1.0", "Pkg 7 is here", "https://example.com/post", false)]
    [Arguments("5.8.2", "Announcing TypeScript 5.9", "https://example.com/post", false)]
    [Arguments("5.8.2", "Announcing Pkg 15.8", "https://example.com/2025/05/08/post", false)]
    [Arguments("5.8.2", "Blog", "https://example.com/", false)]
    [Arguments("11.0.0", "News", "https://example.com/2024/05/11/news", false)]
    public async Task IsArticleAbout_ReadsTheTitleAndTheAddress(string version, string title, string url, bool expected) =>
        await Assert.That(Parse("<p>Notes</p>", title, url).IsArticleAbout(version)).IsEqualTo(expected);
}
