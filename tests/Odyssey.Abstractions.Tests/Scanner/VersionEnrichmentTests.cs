using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Tests.Scanner;

/// <summary>
/// A notes link comes from an upstream source and ends up as a link in a report, so only a plain web link is kept.
/// </summary>
public sealed class VersionEnrichmentTests
{
    [Test]
    [Arguments("https://github.com/o/r/releases/tag/v1.0.0")]
    [Arguments("http://example.test/changes")]
    public async Task Url_PlainWebLink_IsKept(string url)
    {
        var enrichment = new VersionEnrichment(ScanSourceType.GitHubReleases, "notes", url);

        await Assert.That(enrichment.Url).IsEqualTo(url);
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("file:///etc/passwd")]
    [Arguments("/relative/notes")]
    [Arguments("https://user:secret@example.test/notes")]
    [Arguments("not a url")]
    [Arguments("https://example.test/notes?token=abc")]
    [Arguments("https://example.test/notes#sig=abc")]
    [Arguments(" https://example.test/notes")]
    [Arguments("https://example.test/notes\n")]
    [Arguments("https://example.test/no tes")]
    public async Task Url_NotAPlainWebLink_IsDropped(string url)
    {
        var enrichment = new VersionEnrichment(ScanSourceType.Changelog, "notes", url);

        await Assert.That(enrichment.Url).IsEmpty();
    }

    [Test]
    public async Task Url_Null_IsEmpty()
    {
        var enrichment = new VersionEnrichment(ScanSourceType.Changelog, "notes", null!);

        await Assert.That(enrichment.Url).IsEmpty();
    }

    [Test]
    public async Task Url_LongerThanTheColumn_IsDropped()
    {
        var url = "https://example.test/" + new string('a', VersionBounds.MaxReleaseNotesUrlLength);

        await Assert.That(new VersionEnrichment(ScanSourceType.Changelog, "notes", url).Url).IsEmpty();
    }

    [Test]
    public async Task With_UnsafeUrl_IsDropped()
    {
        var enrichment = new VersionEnrichment(ScanSourceType.Changelog, "notes") with { Url = "javascript:alert(1)" };

        await Assert.That(enrichment.Url).IsEmpty();
    }
}
