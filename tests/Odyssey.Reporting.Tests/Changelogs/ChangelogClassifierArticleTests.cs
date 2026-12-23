namespace Odyssey.Reporting.Changelogs.Tests;

/// <summary>Release announcements describe a break under a subheading, in paragraphs instead of a list.</summary>
public sealed class ChangelogClassifierArticleTests
{
    [Test]
    [Arguments("## Notable Behavioral Changes")]
    [Arguments("## Behavioural changes")]
    [Arguments("## Breaking Changes")]
    [Arguments("## Fixes and Breaking Changes")]
    [Arguments("## New Breaking Changes")]
    [Arguments("## Correctness Fixes and Breaking Changes")]
    [Arguments("### The following issues are marked as breaking changes")]
    public async Task Classify_BreakingHeading_ListsItsItems(string heading) =>
        await Assert.That(ChangelogClassifier.Classify([$"{heading}\n- The old flag is gone"]).BreakingChanges)
            .IsEquivalentTo(["The old flag is gone"]);

    [Test]
    [Arguments("## Non-breaking changes")]
    [Arguments("## No breaking changes")]
    [Arguments("## No Behavioral Changes")]
    [Arguments("## How we avoid behavioral changes in patches")]
    public async Task Classify_HeadingThatDeniesABreak_ListsNothing(string heading) =>
        await Assert.That(ChangelogClassifier.Classify([$"{heading}\n- The old flag stays"]).BreakingChanges).IsEmpty();

    [Test]
    public async Task Classify_BreakingSectionInParagraphs_ListsEachSubheading()
    {
        var result = ChangelogClassifier.Classify(["""
            ## New option
            Text.
            ## Notable Behavioral Changes
            Some of these can affect a build.
            ### lib.d.ts
            Types for the DOM changed.
            ### Import assertions under --module nodenext
            They are an error now.
            ```
            ### not a heading
            ```
            ## What's Next?
            ### The next version
            It comes in May.
            """]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["lib.d.ts", "Import assertions under --module nodenext"]);
        await Assert.That(result.Signals.Section).IsEqualTo(2);
        await Assert.That(result.Signals.LinesScanned).IsGreaterThanOrEqualTo(result.Signals.LinesClassified);
    }

    [Test]
    [Arguments("## Breaking changes\n### core\n- Dropped Node 18")]
    [Arguments("## Breaking changes\n### core\nThis one matters:\n- Dropped Node 18")]
    [Arguments("## Breaking changes\n### core\n#### server\n- Dropped Node 18")]
    [Arguments("## Breaking changes\n### core\n\n### server\n- Dropped Node 18")]
    [Arguments("## Breaking changes\n### How to fix it\nUpgrade Node.\n### server\n- Dropped Node 18")]
    [Arguments("## Breaking changes\n- Dropped Node 18\n### How to fix it\nUpgrade Node.")]
    public async Task Classify_BreakingSectionWithAList_ListsOnlyItsItems(string document) =>
        await Assert.That(ChangelogClassifier.Classify([document]).BreakingChanges).IsEquivalentTo(["Dropped Node 18"]);

    [Test]
    [Arguments("### Removed the foo option\nIt is gone.\n### Bar is strict\nIt throws now.", "Removed the foo option|Bar is strict")]
    [Arguments("### New default port\nIt is 80.\n### Changed default host\nIt is any.", "New default port|Changed default host")]
    [Arguments("### Bar is strict\nYou must pass a flag.\n### Baz\nIt throws now.", "Bar is strict|Baz")]
    [Arguments("### Bar is strict\n```\nbar({ strict: true })\n```", "Bar is strict")]
    public async Task Classify_AnySubheadingOfABreakingSection_IsListed(string section, string expected) =>
        await Assert.That(ChangelogClassifier.Classify([$"## Breaking changes\n{section}"]).BreakingChanges)
            .IsEquivalentTo(expected.Split('|'));

    [Test]
    public async Task Classify_SectionsNestedInABreakingOne_KeepTheirOwnCategory()
    {
        var result = ChangelogClassifier.Classify(
            ["## Breaking changes\n### Added\n- A flag\n### Migrating from version 5\n- Pass the flag"]);

        await Assert.That(result.NewFeatures).IsEquivalentTo(["A flag"]);
        await Assert.That(result.MigrationSteps).IsEquivalentTo(["Pass the flag"]);
        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Classify_ParagraphsUnderAnotherSection_AreNotListed()
    {
        var result = ChangelogClassifier.Classify(["## New features\n### Faster builds\nThey are faster."]);

        await Assert.That(result.NewFeatures).IsEmpty();
    }
}
