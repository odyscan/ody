using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

/// <summary>Documents written as bare entry lists, with a release line and no list markers.</summary>
public sealed class ChangelogClassifierBareEntryListTests
{
    /// <summary>
    /// FluentValidation's <c>Changelog.txt</c> shape. The release line on top shows the document is all
    /// entries, so the marker is optional and present tense counts: its breaks read <c>Removes</c>.
    /// </summary>
    [Test]
    public async Task Classify_WithBareReleaseLine_ReadsUnmarkedLinesAsEntries()
    {
        var document = """
            12.0.0 - 5 May 2025
            Drops support for netstandard2.0, netstandard2.1, .net 5, .net 6 and .net 7
            Add support for dependent rules for custom rules
            Removes deprecated DI extensions
            Remove the ability to disable the root-model null check
            Deprecate validator factories
            Use Zomp.SyncMethodGenerator to clean up internal sync/async code paths
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(3);
        await Assert.That(result.BreakingChanges).Contains(x => x.Contains("Removes deprecated DI extensions"));
        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.Deprecations).Count().IsEqualTo(1);
        await Assert.That(result.Signals.BareVerb).IsEqualTo(5);
    }

    /// <summary>
    /// Prose has no bullets either, so the release line, not a missing marker, is what opens a bare list.
    /// </summary>
    [Test]
    [Arguments("Removed APIs are documented in the migration guide.")]
    [Arguments("Adds up to a much smaller install footprint overall.")]
    [Arguments("Removes nothing you depend on")]
    public async Task Classify_WithoutABareReleaseLine_StillRequiresTheMarker(string document)
    {
        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    /// <summary>A verb glued to more of an identifier is code, not an entry.</summary>
    [Test]
    public async Task Classify_WithVerbInsideAnIdentifier_ClassifiesNothing()
    {
        var result = ChangelogClassifier.Classify(["2.0.0\n_remove_cache() is now private\nadd_handler moved"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    /// <summary>Where entries are marked, "Remove the old key" is as likely an instruction as a description.</summary>
    [Test]
    public async Task Classify_WithPresentTenseInAMarkedDocument_ClassifiesNothing()
    {
        var document = """
            ## What's Changed
            - Remove the old key from your config before upgrading
            - Add the new adapter to your DI container
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    /// <summary>
    /// FluentValidation's older releases use bullets in a bare file. A marked line is still read by
    /// position and counted as an ordinary verb.
    /// </summary>
    [Test]
    public async Task Classify_WithBareReleaseLineAndBullets_CountsMarkedLinesAsOrdinaryVerbs()
    {
        var document = """
            5.0.0 - 1 Jan 2015
            * Added ShouldHaveValidationError extension method for testing validators
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.Signals.Verb).IsEqualTo(1);
        await Assert.That(result.Signals.BareVerb).IsEqualTo(0);
    }

    /// <summary>
    /// A release line ends after its version or goes on with punctuation, so numbers in prose don't count.
    /// </summary>
    [Test]
    [Arguments("2.5x faster startup")]
    [Arguments("3.5 GB smaller image")]
    [Arguments("1.2.3 was skipped because the tag was never pushed")]
    public async Task Classify_WithNumericProse_IsNotABareReleaseLine(string prose)
    {
        var result = ChangelogClassifier.Classify([prose + "\nRemoves the legacy adapter"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    /// <summary>
    /// The forms <c>GitHubChangelogEnricher</c> opens a section on must open a bare list here too, or its
    /// unmarked entries go silent. <c>7.0.0b1</c> is lxml's shape, which <c>lxml-bare-prose.txt</c> needs.
    /// </summary>
    [Test]
    [Arguments("12.0.0 - 5 May 2025")]
    [Arguments("7.0.0b1 (2026-0?-??)")]
    [Arguments("[12.0.0] - 2024-01-01")]
    [Arguments("V1.2.3:")]
    [Arguments("12.0.0 [yanked]")]
    [Arguments("9.13.6 / 2026-12-15")]
    [Arguments("12.0.0 – 5 May 2025")]
    [Arguments("12.0.0 — 5 May 2025")]
    [Arguments("12.0.0 (5 May 2025)")]
    [Arguments("12.0.0, 5 May 2025")]
    public async Task Classify_WithAReleaseLineTheExtractorAccepts_OpensABareEntryList(string releaseLine)
    {
        var result = ChangelogClassifier.Classify([releaseLine + "\nRemoves the legacy adapter"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithMultipleDocuments_DoesNotLeakBareListState()
    {
        var bare = "12.0.0 - 5 May 2025\nRemoves deprecated DI extensions";
        var prose = "Removes nothing you depend on";

        var result = ChangelogClassifier.Classify([bare, prose]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.Signals.BareVerb).IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithBareReleaseLineInsideAFence_IsNotABareEntryList()
    {
        var document = """
            ## What's Changed

            ```
            12.0.0 - 5 May 2025
            ```

            Removed APIs are documented in the migration guide.
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Signals.BareVerb).IsEqualTo(0);
    }

    [Test]
    public async Task Classify_CountsTheLabelAndBareVerbSignalsApart()
    {
        var labelled = "* Change - Removed obsolete JsonConverter.GetSchema method";
        var bare = "12.0.0 - 5 May 2025\nRemoves deprecated DI extensions";

        var signals = ChangelogClassifier.Classify([labelled, bare]).Signals;

        await Assert.That(signals.Label).IsEqualTo(1);
        await Assert.That(signals.BareVerb).IsEqualTo(1);
        await Assert.That(signals.Verb).IsEqualTo(0);
    }
}
