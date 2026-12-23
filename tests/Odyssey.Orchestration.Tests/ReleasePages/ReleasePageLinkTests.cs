namespace Odyssey.Orchestration.ReleasePages.Tests;

public sealed class ReleasePageLinkTests
{
    private const string TypeScriptBody = """
        Note: this tag was recreated to point at the correct commit. The npm package contained the correct content.

        For release notes, check out the [release announcement](https://devblogs.microsoft.com/typescript/announcing-typescript-5-8/).

        * [fixed issues query for Typescript 5.8.0 (Beta)](https://github.com/Microsoft/TypeScript/issues?q=milestone%3A%22TypeScript+5.8.0%22).
        * [fixed issues query for Typescript 5.8.3 (Stable)](https://github.com/Microsoft/TypeScript/issues?q=milestone%3A%22TypeScript+5.8.3%22).
        * *No specific changes for TypeScript 5.8.3 (Stable)*

        Downloads are available on:
        * [npm](https://www.npmjs.com/package/typescript)
        """;

    private const string BareLinkBody =
        "https://devblogs.microsoft.com/typescript/announcing-typescript-7-0/\n\nThis tag was originally released at: "
        + "https://github.com/microsoft/typescript-go/releases/tag/typescript%2Fv7.0.2";

    [Test]
    [Arguments(TypeScriptBody, "https://devblogs.microsoft.com/typescript/announcing-typescript-5-8/")]
    [Arguments(BareLinkBody, "https://devblogs.microsoft.com/typescript/announcing-typescript-7-0/")]
    [Arguments("Changelog: https://docs.cypress.io/app/references/changelog#16-6-0", "https://docs.cypress.io/app/references/changelog#16-6-0")]
    [Arguments("Release notes: https://xunit.net/releases/v3/4.0.4.", "https://xunit.net/releases/v3/4.0.4")]
    [Arguments("See [the blog](https://example.com/blog/5) for the release notes.", "https://example.com/blog/5")]
    [Arguments("[Docs](https://example.com/docs) for this release, [announcement](https://example.com/a)", "https://example.com/a")]
    public async Task Of_BodyThatOnlyPointsElsewhere_GivesThePage(string body, string expected) =>
        await Assert.That(ReleasePageLink.Of(body)?.AbsoluteUri).IsEqualTo(expected);

    [Test]
    [Arguments("")]
    [Arguments("Fixed a crash on startup.")]
    [Arguments("Read [our post](https://example.com/you-do-not-need-us).")]
    [Arguments("Release notes: http://example.com/releases/1")]
    [Arguments("Release notes: https://github.com/owner/repo/blob/main/CHANGELOG.md")]
    [Arguments("Release notes: https://www.nuget.org/packages/Serilog/4.4.1")]
    [Arguments("Release notes: https://docs.npmjs.com/release-notes")]
    [Arguments("Release notes: https://user:secret@example.com/releases/1")]
    [Arguments("Release notes: https://example.com:6379/releases/1")]
    [Arguments("Fixed crash. Thanks to [Release Drafter](https://example.com/tool)")]
    [Arguments("- Removed the foo option\n- Fixed a crash\n\nAnnouncement: https://example.com/blog/pkg-5-8")]
    [Arguments("* No longer runs on Node 18\n\nRelease notes: https://example.com/a")]
    [Arguments("1. Removed it in [the change](https://github.com/o/r/pull/12)\n\nRelease notes: https://example.com/a")]
    public async Task Of_NoPageToRead_GivesNone(string body) =>
        await Assert.That(ReleasePageLink.Of(body)).IsNull();

    [Test]
    public async Task Of_BodyWithItsOwnNotes_GivesNone()
    {
        var body = "See the [release notes](https://example.com/releases/10).\n"
            + string.Concat(Enumerable.Range(0, 20).Select(i => $"* Fixed the crash number {i} on startup\n"));

        await Assert.That(ReleasePageLink.Of(body)).IsNull();
    }
}
