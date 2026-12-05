using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherDialectTests
{
    /// <summary>
    /// The end of a section must use the same dialect as its start, or the section runs to the end of the file.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_BareVersionDialect_ExtractsSectionAndStopsAtTheNextVersion()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", BareVersionChangelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Removes deprecated DI extensions");
        await Assert.That(result.Text).DoesNotContain("WithState");
    }

    /// <summary>
    /// Lines are split on <c>\n</c>, so a CRLF file leaves a <c>\r</c> where a bare release line's version is read.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_CrlfLineEndings_ReadsTheSectionTheSameWay()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", BareVersionChangelog.ReplaceLineEndings("\r\n"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Removes deprecated DI extensions");
        await Assert.That(result.Text).DoesNotContain("WithState");
    }

    /// <summary>One `##` line in a large bare changelog must not outvote every real release line in it.</summary>
    [Test]
    public async Task EnrichVersionAsync_BareVersionDialect_OneStrayHeadingDoesNotDecideTheFile()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", "## 2.0 upgrade notes\n\n" + BareVersionChangelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Removes deprecated DI extensions");
    }

    /// <summary>
    /// The dialect is decided per file, so a Markdown changelog's body can open a line with a version
    /// and still be prose. Making the heading marker merely optional would cut the section short here.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_MarkdownDialect_BareVersionInBodyDoesNotEndTheSection()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(
            "/CHANGELOG.md",
            "# Changelog\n\n## [1.0.0] - 2024-01-01\n- Initial release\n1.2.3 was skipped\n- Final note\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Final note");
    }

    /// <summary>
    /// In the bare dialect a leading number is the only signal. A release line ends after its version or goes
    /// on with punctuation; "2.5x faster" and "3.5 GB smaller" run straight into a word.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_BareVersionDialect_NumericProseIsNotAVersion()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", "12.0.0 - 5 May 2025\n2.5x faster startup\n3.5 GB smaller image\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("3.5 GB smaller image");
    }

    /// <summary>Two-component releases: CalVer, and projects that never cut a patch.</summary>
    [Test]
    public async Task EnrichVersionAsync_BareVersionDialect_TwoComponentReleaseIsAVersion()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", "2025.10 - 5 May 2025\nAdds the new pipeline\n\n2025.9 - 1 Apr 2025\nOlder change\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "2025.10", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Adds the new pipeline");
        await Assert.That(result.Text).DoesNotContain("Older change");
    }

    [Test]
    [Arguments("## 11.0", "11.0.0")]
    [Arguments("## 13", "13.0.0")]
    [Arguments("## 100", "100.0.0")]
    [Arguments("## [13]", "13.0.0")]
    [Arguments("## v13 (2025-11-19)", "13.0.0")]
    [Arguments("## 13 - May 5, 2025", "13.0.0")]
    [Arguments("## 4.0.0.0", "4.0.0")]
    [Arguments("## 4.6.0", "4.6")]
    [Arguments("## 2.0-beta.1", "2.0.0-beta.1")]
    public async Task EnrichVersionAsync_HeadingSpellingTheVersionWithOtherTrailingZeros_ExtractsSection(
        string heading, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n{heading}\n- Change A\n\n## 1\n- Older change\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Change A");
        await Assert.That(result!.Text).DoesNotContain("Older change")
            .Because("the next version heading, padded or not, ends the section");
    }

    [Test]
    [Arguments("## 2.0", "2.0.0-beta.1")]
    [Arguments("## 2.0.0-beta.1", "2.0")]
    [Arguments("## 2.0.0+build.1", "2.0")]
    public async Task EnrichVersionAsync_PrereleaseAgainstItsPaddedStable_DoesNotMatch(string heading, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n{heading}\n- Change A\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_HeadingWithNoBody_IsJustTheHeading()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", "# Changelog\n\n## 1.0.0\n## 0.9.0\n- Older change\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("## 1.0.0");
    }

    [Test]
    public async Task EnrichVersionAsync_ExactAndPaddedHeadings_TakesTheExact()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", "# Changelog\n\n## 4.6\n- Padded\n\n## 4.6.0\n- Exact\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "4.6.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Exact");
        await Assert.That(result!.Text).DoesNotContain("Padded");
    }

    [Test]
    [Arguments("12.0.0 - 5 May 2025\n- Change A\n13\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 3 things we fixed\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 2024-01-01\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 1: Setup\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 3 (optional)\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 2024\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 13-beta\n- Still 12\n")]
    [Arguments("## 12.0.0\n- Change A\n## 1-2\n- Still 12\n")]
    public async Task EnrichVersionAsync_LoneNumberThatIsNotAHeadedVersion_DoesNotEndTheSection(string changelog)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", changelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Still 12")
            .Because("a lone number is a version only in a Markdown heading that it ends or that follows it with a date, "
                + "and never a four-digit year");
    }

    [Test]
    public async Task EnrichVersionAsync_BareLoneNumber_DoesNotOpenASection()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", "13\n- Prose\n\n12.0.0 - 5 May 2025\n- Change A\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "13.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }
}
