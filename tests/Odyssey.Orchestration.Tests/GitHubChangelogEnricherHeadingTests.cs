using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherHeadingTests
{
    [Test]
    [Arguments("# 2.1.0 (2026-12-17)", "# 2.0.0 (2026-12-01)")]
    [Arguments("# [2.1.0](https://github.com/o/r/compare/v2.0.0...v2.1.0) (2026-12-17)", "# [2.0.0](https://github.com/o/r) (2026-12-01)")]
    [Arguments("# 2.1.0 \"terbium-terrace\" (2026-12-16)", "# 2.0.0 \"plastic-pin\" (2026-12-01)")]
    [Arguments("#### 2.1.0", "#### 2.0.0")]
    [Arguments("## NUnit 2.1.0 - November 26, 2026", "## NUnit 2.0.0 - May 5, 2026")]
    [Arguments("### Version 2.1.0 (2026/10/15)", "### Version 2.0.0 (2026/05/15)")]
    [Arguments("## [Stable Release 2.1.0] - 2026-12-16", "## [Stable Release 2.0.0] - 2026-05-16")]
    [Arguments("# Changes in D3 2.1", "# Changes in D3 2.0")]
    [Arguments("2.1.0 / 2026-12-15\n==================", "2.0.0 / 2026-05-15\n==================")]
    public async Task EnrichVersionAsync_HeadingShape_ReadsOnlyTheVersionsSection(string heading, string olderHeading)
    {
        var text = await SectionAsync($"Intro\n\n{heading}\n\n- New change\n\n{olderHeading}\n\n- Older change\n", "2.1.0");

        await Assert.That(text).Contains("New change");
        await Assert.That(text!).DoesNotContain("Older change");
    }

    [Test]
    [Arguments("### Version 6.0 RC1 (2025/04/25)", "6.0.0-rc1")]
    [Arguments("### Version 6.0 Preview 1", "6.0.0-preview1")]
    [Arguments("### 6.0.0 Beta.2", "6.0.0-beta.2")]
    [Arguments("### 6.0.0 RC 1", "6.0.0-rc.1")]
    [Arguments("### Version 6.0-Preview 3 (2025/04/25)", "6.0.0-preview3")]
    [Arguments("### Version 6.0.0 Release Candidate 3 - May 5, 2025", "6.0.0-rc.3")]
    public async Task EnrichVersionAsync_PrereleaseWrittenAsWords_IsAReleaseOfItsOwn(string heading, string version)
    {
        var changelog = $"### Version 5.5\n- Stable fix\n\n{heading}\n- Early change\n\n### Version 5.4\n- Older change\n";

        await Assert.That(await SectionAsync(changelog, "5.5.0")).DoesNotContain("Early change");
        await Assert.That(await SectionAsync(changelog, version)).Contains("Early change").And.DoesNotContain("Older change");
        await Assert.That(await SectionAsync(changelog, "6.0.0")).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_FinalReleaseWrittenAsWords_IsTheStableVersion()
    {
        const string changelog = "## NUnit 3.0.1\n- Fix\n\n## NUnit 3.0.0 Final Release - November 15, 2015\n- Big change\n";

        await Assert.That(await SectionAsync(changelog, "3.0.1")).DoesNotContain("Big change");
        await Assert.That(await SectionAsync(changelog, "3.0.0")).Contains("Big change");
    }

    [Test]
    [Arguments("## Release 2.0.0")]
    [Arguments("## Version 2.0")]
    public async Task EnrichVersionAsync_ReleaseOrVersionBeforeTheNumberOnce_IsARelease(string heading)
    {
        var changelog = $"## 3.0.0\n- Three\n\n{heading}\n- Two\n\n## 1.0.0\n- One\n";

        await Assert.That(await SectionAsync(changelog, "3.0.0")).DoesNotContain("Two");
        await Assert.That(await SectionAsync(changelog, "2.0.0")).Contains("Two").And.DoesNotContain("One");
    }

    [Test]
    [Arguments("Version")]
    [Arguments("NUnit")]
    public async Task EnrichVersionAsync_WordedReleaseOneLevelTooDeep_IsARelease(string wording)
    {
        var changelog = $"## {wording} 10.7.1\n- Fix\n\n### {wording} 10.7.0\n- Minor\n\n## {wording} 10.6.0\n- Old\n\n## {wording} 10.5.0\n- Older\n";

        await Assert.That(await SectionAsync(changelog, "10.7.1")).DoesNotContain("Minor");
        await Assert.That(await SectionAsync(changelog, "10.7.0")).Contains("Minor").And.DoesNotContain("Old");
    }

    [Test]
    public async Task EnrichVersionAsync_OnePlainTitleAboveWordedReleases_LosesNone()
    {
        const string changelog = "# 2.0\n\n## NUnit 2.0.1\n- Fix\n\n## NUnit 2.0.0\n- Big change\n";

        await Assert.That(await SectionAsync(changelog, "2.0.1")).Contains("Fix").And.DoesNotContain("Big change");
    }

    [Test]
    public async Task EnrichVersionAsync_AsManyBareLinesAsHeadings_ReadsTheHeadings()
    {
        const string changelog = "## 3.0.0\n- Three\n\n1.0 - 1.9 supported\n2.0 - 2.9 supported\n\n## 2.0.0\n- Two\n";

        await Assert.That(await SectionAsync(changelog, "3.0.0")).Contains("2.9 supported").And.DoesNotContain("Two");
    }

    [Test]
    public async Task EnrichVersionAsync_HeadingLongerThanIsRead_IsStillARelease()
    {
        var changelog = $"## 2.0.0 - {new string('x', 2_000)}\n- Change A\n\n## 1.0.0\n- Older change\n";

        await Assert.That(await SectionAsync(changelog, "2.0.0")).Contains("Change A").And.DoesNotContain("Older change");
    }

    [Test]
    public async Task EnrichVersionAsync_ProseWithASlashInABareFile_DoesNotEndTheSection()
    {
        const string changelog = "2.0.0\n- Change A\n1.5/2.0 ratio\n- Last change\n\n1.0.0/2026-01-01\n- Older change\n";

        await Assert.That(await SectionAsync(changelog, "2.0.0")).Contains("Last change").And.DoesNotContain("Older change");
    }

    [Test]
    public async Task EnrichVersionAsync_PatchHeadedDeeperThanItsMinor_EndsAtTheMinor()
    {
        const string changelog = "## [1.13.1](https://x.y) (2026-02-01)\n- Patch fix\n\n# [1.13.0](https://x.y) (2026-01-01)\n- Minor feature\n";

        await Assert.That(await SectionAsync(changelog, "1.13.1")).DoesNotContain("Minor feature");
        await Assert.That(await SectionAsync(changelog, "1.13.0")).Contains("Minor feature");
    }

    [Test]
    [Arguments("## 8.1.0")]
    [Arguments("## 8.1")]
    public async Task EnrichVersionAsync_PrereleasesNestedUnderTheirStable_StayInItsSection(string heading)
    {
        var changelog = $"{heading}\n### Beta Changelogs\n#### 8.1.0-beta.1\n- Beta one\n#### 8.1.0-beta.0\n- Beta zero\n\n## 8.0.0\n- Older change\n";

        await Assert.That(await SectionAsync(changelog, "8.1.0")).Contains("Beta zero").And.DoesNotContain("Older change");
        await Assert.That(await SectionAsync(changelog, "8.1.0-beta.1")).Contains("Beta one").And.DoesNotContain("Beta zero");
    }

    [Test]
    [Timeout(10_000)]
    public async Task EnrichVersionAsync_LinesBuiltToBeSlowToMatch_AreReadQuickly(CancellationToken cancellationToken)
    {
        var spaces = "# " + new string(' ', 100_000) + "x\n";
        var words = string.Concat(Enumerable.Repeat("# " + string.Concat(Enumerable.Repeat("to ", 160)) + "\n", 2_000));

        var text = await SectionAsync($"{spaces}{words}## 2.0.0\n- Change A\n", "2.0.0").WaitAsync(cancellationToken);

        await Assert.That(text).Contains("Change A");
    }

    [Test]
    public async Task EnrichVersionAsync_WordedHeadingAmongPlainOnesOfItsLevel_IsARelease()
    {
        const string changelog = "# 3.10.1\n- Patch fix\n\n# Prettier 3.10\n- Minor\n\n# 3.9.1\n- Old\n\n# Prettier 3.9\n- Older\n";

        await Assert.That(await SectionAsync(changelog, "3.10.0")).Contains("Minor");
        await Assert.That(await SectionAsync(changelog, "3.10.1")).DoesNotContain("Minor");
    }

    [Test]
    [Arguments("### Node.js 18.0\n- Text\n### Node.js 20.0")]
    [Arguments("## Migrating from 1.0\n- Text\n## Migrating from 1.5")]
    [Arguments("## Changes Since 2.0.0-rc.1\n- Text\n## Changes Since 2.0.0-rc.2")]
    [Arguments("## Support for Xcode 16.0")]
    [Arguments("#### 2.5x faster startup")]
    [Arguments("### Node.js 18.0\n- Text\n### Node.js 20.0\n- Text\n### Node.js 22.0")]
    [Arguments("#### 1.1 Setup")]
    [Arguments("#### 1.1: Setup")]
    [Arguments("#### 1.1")]
    [Arguments("#### 4.7.2 (net framework)")]
    [Arguments("### 1.5 Migration guide")]
    [Arguments("### 1.5.0 compatibility")]
    [Arguments("# 3")]
    [Arguments("#### 3")]
    [Arguments("```md\n## 1.5.0\n```")]
    [Arguments("```md\n#### 1.5.0\n```")]
    [Arguments("````md\n```\n## 1.5.0\n```\n````")]
    [Arguments("~~~\n```\n## 1.5.0\n~~~")]
    [Arguments("```code``` starts a line")]
    [Arguments("```shell\n# 1.9.0\ntool install\n```")]
    [Arguments("  ```shell\n# 1.9.0\n  ```")]
    public async Task EnrichVersionAsync_HeadingInsideASection_DoesNotEndIt(string bodyLines)
    {
        var text = await SectionAsync($"## 2.0.0\n- Change A\n{bodyLines}\n- Last change\n\n## 1.0.0\n- Older change\n", "2.0.0");

        await Assert.That(text).Contains("Last change");
        await Assert.That(text!).DoesNotContain("Older change");
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseAfterAClosedCodeBlock_IsRead()
    {
        const string changelog = "# 3.0.0\n````md\n## 1.2.3\n````\n- Three\n\n# 2.0.0\n- Two\n\n# 1.0.0\n- One\n";

        await Assert.That(await SectionAsync(changelog, "2.0.0")).Contains("Two").And.DoesNotContain("One");
        await Assert.That(await SectionAsync(changelog, "1.2.3")).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments("## 0.9.0\n```\nold\n```\n")]
    public async Task EnrichVersionAsync_CodeFenceThatNeverCloses_HidesNoRelease(string later)
    {
        var text = await SectionAsync($"## 2.0.0\n```shell\n- Change A\n\n## 1.0.0\n- Older change\n{later}", "1.0.0");

        await Assert.That(text).Contains("Older change");
    }

    [Test]
    [Arguments("## 5.0.0 – 5.0.3", "5.0.0")]
    [Arguments("## 5.0.0 – 5.0.3", "5.0.2")]
    [Arguments("## [5.0.0 - 5.0.3] - 2026-01-01", "5.0.3")]
    [Arguments("## 5.0.0 to 5.0.3", "5.0.1")]
    [Arguments("# 5.0.0, 5.0.1", "5.0.1")]
    [Arguments("## 5.0.1, 4.9.2 (December 18, 2026)", "4.9.2")]
    [Arguments("## 5.0.0 / 5.0.1", "5.0.1")]
    [Arguments("## 5.0.0, 5.0.1-beta.1", "5.0.1-beta.1")]
    [Arguments("## 5.0.0 - 5.0.3-rc.1", "5.0.3-rc.1")]
    [Arguments("## 5.0.0 - 5.0.3-rc.1", "5.0.2")]
    public async Task EnrichVersionAsync_HeadingForSeveralVersions_GivesEachItsSection(string heading, string version)
    {
        await Assert.That(await SectionAsync($"{heading}\n- Change A\n\n## 1.0.0\n- Older change\n", version)).Contains("Change A");
    }

    [Test]
    [Arguments("## 5.0.0 – 5.0.3", "5.0.4")]
    [Arguments("## 5.0.0 – 5.0.3", "5.0.2-beta.1")]
    [Arguments("## 5.0.0 - 5.12.2026", "5.6.0")]
    [Arguments("## 5.0.0, 5.0.1-beta.1", "5.0.1")]
    [Arguments("## 5.0.0 - 5.0.3-rc.1", "5.0.3")]
    [Arguments("## 5.0.0 - 6.0.0", "5.6.0")]
    [Arguments("## 5.0.0, 5.12.2026", "5.12.2026")]
    public async Task EnrichVersionAsync_VersionOutsideTheHeadingsRange_HasNoSection(string heading, string version)
    {
        await Assert.That(await SectionAsync($"{heading}\n- Change A\n\n## 1.0.0\n- Older change\n", version)).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_RangeAndOwnHeading_TakesTheOwn()
    {
        const string changelog = "## 5.0.0 – 5.0.3\n- Summary\n\n## 5.0.2\n- Own change\n";

        await Assert.That(await SectionAsync(changelog, "5.0.2")).Contains("Own change").And.DoesNotContain("Summary");
    }

    private static async Task<string?> SectionAsync(string changelog, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/HEAD/CHANGELOG.md", changelog);

        return (await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))?.Text;
    }
}
