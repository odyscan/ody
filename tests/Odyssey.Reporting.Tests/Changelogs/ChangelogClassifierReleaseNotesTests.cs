using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

/// <summary>
/// Release-note shapes that look like entries but are not: GitHub's contributor credits, a label bullet over
/// its nested items, and a full stop inside a URL or a version.
/// </summary>
public sealed class ChangelogClassifierReleaseNotesTests
{
    [Test]
    public async Task Classify_WithGitHubNewContributorsSection_ClassifiesNothing()
    {
        var document = """
            ## New Contributors
            * @marco-ippolito made their first contribution in https://github.com/expressjs/express/pull/5565
            * @inigomarquinez made their first contribution in https://github.com/expressjs/express/pull/5590

            **Full Changelog**: https://github.com/expressjs/express/compare/v5.0.0-beta.3...v5.0.0
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    [Arguments("## 🎉 New Contributors")]
    [Arguments("### New contributors")]
    public async Task Classify_WithNewContributorsHeadingVariant_ClassifiesNothing(string heading)
    {
        var result = ChangelogClassifier.Classify([$"{heading}\n* @alice made their first contribution in https://github.com/acme/widget/pull/1"]);

        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    public async Task Classify_WithFeaturesHeadingAfterNewContributors_ReportsTheFeatures()
    {
        var document = """
            ## New Contributors
            * @alice made their first contribution in https://github.com/o/r/pull/1
            ## Features
            * Support for parallel scans
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).IsEquivalentTo(["Support for parallel scans"]);
    }

    [Test]
    [Arguments("### New\n- Support for parallel scans")]
    [Arguments("### New features\n- Support for parallel scans")]
    public async Task Classify_WithNewSectionThatIsNotContributors_StillReportsFeatures(string document)
    {
        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments(
        "- Added a retry policy by @alice in https://github.com/o/r/pull/1",
        "Added a retry policy by @alice in https://github.com/o/r/pull/1")]
    [Arguments("- Added support for Node 0.10 and .NET 8", "Added support for Node 0.10 and .NET 8")]
    [Arguments("- Added a retry policy. It backs off exponentially.", "Added a retry policy.")]
    [Arguments("12. Added a retry policy. It backs off.", "Added a retry policy.")]
    public async Task Classify_WithFullStopThatEndsNoSentence_CutsOnlyAtTheSentenceEnd(string line, string expected)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.NewFeatures).IsEquivalentTo([expected]);
    }

    [Test]
    [Arguments("- Added a retry policy")]
    [Arguments("* Added a retry policy")]
    [Arguments("+ Added a retry policy")]
    [Arguments("1. Added a retry policy")]
    [Arguments("2) Added a retry policy")]
    public async Task Classify_ListItem_DropsTheMarker(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.NewFeatures).IsEquivalentTo(["Added a retry policy"])
            .Because("the report writes its own list marker");
    }

    /// <summary>The ua-parser-js 2.0.0-beta.3 shape: the labels group the changes indented under them.</summary>
    [Test]
    public async Task Classify_WithLabelBulletOverNestedItems_ClassifiesTheItemsByTheLabel()
    {
        var document = """
            - Breaking:
              - AR/VR devices moved to new device type: `xr`
              - New property in `browser`: `type`
            - New features:
              - Parse directly from command line using `npx ua-parser-js`
            - Add new browser: Pico Browser, Twitter, Wolvic
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
        [
            "AR/VR devices moved to new device type: `xr`",
            "New property in `browser`: `type`"
        ]);
        await Assert.That(result.NewFeatures).IsEquivalentTo(
            ["Parse directly from command line using `npx ua-parser-js`"]);
    }

    [Test]
    [Arguments("- **Breaking changes:**")]
    [Arguments("- **Breaking**:")]
    [Arguments("- *Breaking:*")]
    [Arguments("- _Breaking_:")]
    [Arguments("* BREAKING CHANGE:")]
    public async Task Classify_WithEmphasisedLabelBullet_ClassifiesTheItemsByTheLabel(string label)
    {
        var result = ChangelogClassifier.Classify([$"{label}\n  - The v1 endpoint is gone"]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["The v1 endpoint is gone"]);
    }

    /// <summary>The phrases that make a line a migration step make a label or a heading one too.</summary>
    [Test]
    [Arguments("- Action required:")]
    [Arguments("- **Manual intervention:**")]
    [Arguments("### Action required")]
    public async Task Classify_WithImperativeLabel_ReportsItsItemsAsMigrationSteps(string label)
    {
        var result = ChangelogClassifier.Classify([$"{label}\n  - Rename the config key"]);

        await Assert.That(result.MigrationSteps).IsEquivalentTo(["Rename the config key"]);
    }

    [Test]
    public async Task Classify_WithLineBackAtTheLabelIndent_EndsTheLabel()
    {
        var document = """
            - Breaking:
              - Renamed the parser options
            - Fixed a crash on empty input
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithUnknownLabelUnderALabel_KeepsTheOuterLabel()
    {
        var document = """
            - Breaking:
              - Windows:
                - The legacy installer is gone
              - The v1 endpoint is gone
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
            ["The legacy installer is gone", "The v1 endpoint is gone"]);
    }

    [Test]
    public async Task Classify_WithHeadingAfterALabel_EndsTheLabel()
    {
        var document = """
            - Breaking:
              - Renamed the parser options
            ## Internal
              - Tidied up the logging
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["Renamed the parser options"]);
    }

    /// <summary>A silent label owns its items, as <c>### Fixed</c> does.</summary>
    [Test]
    public async Task Classify_WithSilentLabel_ClassifiesItsItemsAsNothing()
    {
        var result = ChangelogClassifier.Classify(["- Fixed:\n  - Added a missing null check"]);

        await Assert.That(result.NewFeatures).IsEmpty();
    }

    /// <summary>
    /// A label with nothing under it adds nothing, not even a break: a label with no text is not an entry.
    /// </summary>
    [Test]
    public async Task Classify_WithLabelAndNoItems_ClassifiesNothing()
    {
        var result = ChangelogClassifier.Classify(["- Breaking:\n- Renamed the parser options"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    /// <summary>A label is structure, like a heading, so it is not a scanned line.</summary>
    [Test]
    public async Task Classify_WithLabelBullet_CountsOnlyItsItemsScanned()
    {
        var signals = ChangelogClassifier.Classify(["- Breaking:\n  - The v1 endpoint is gone"]).Signals;

        await Assert.That(signals.LinesScanned).IsEqualTo(1);
        await Assert.That(signals.Section).IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithUnknownLabelUnderASection_KeepsTheSection()
    {
        var document = """
            ### Removed
            - Windows:
              - The legacy installer
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["The legacy installer"]);
    }
}
