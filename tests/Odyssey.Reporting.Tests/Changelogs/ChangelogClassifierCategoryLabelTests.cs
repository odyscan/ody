using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

/// <summary>Bullets that open with a category label: <c>* Change - Removed …</c>.</summary>
public sealed class ChangelogClassifierCategoryLabelTests
{
    /// <summary>The label is read through the same table as section headings.</summary>
    [Test]
    [Arguments("* New feature - Added JsonSerializer support", "NewFeatures")]
    [Arguments("* Change - Removed obsolete JsonConverter.GetSchema method", "BreakingChanges")]
    [Arguments("* Change - Obsoleted SerializationBinder", "Deprecations")]
    public async Task Classify_WithCategoryLabelOpeningTheBullet_ClassifiesByIt(string line, string expected)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(ChangelogBucket.Of(result, expected)).Count().IsEqualTo(1);
    }

    /// <summary>The scanner labels the items of a vendor's other products like this.</summary>
    [Test]
    [Arguments("- Highcharts Stock - Added a legend", "NewFeatures")]
    [Arguments("- Highcharts Stock - Removed the old navigator", "BreakingChanges")]
    [Arguments("###### UPGRADE NOTES\n\n- Highcharts Stock - Use b instead of a", "MigrationSteps")]
    [Arguments("- Highcharts Stock - Breaking change: a is gone", "BreakingChanges")]
    [Arguments("- Highcharts Stock - **[BREAKING]** a is gone", "BreakingChanges")]
    [Arguments("- Highcharts Stock - feat!: rename a", "BreakingChanges")]
    [Arguments("- Highcharts Stock - You must rename a", "MigrationSteps")]
    public async Task Classify_WithProductNameOpeningTheBullet_ClassifiesTheRestAndKeepsTheName(string notes, string expected)
    {
        var entry = ChangelogBucket.Of(ChangelogClassifier.Classify([notes]), expected).Single();

        await Assert.That(entry).StartsWith("Highcharts Stock - ");
    }

    /// <summary>
    /// Skipping the label would make these new features. Read as a section, "Fix" owns the line and it
    /// adds nothing.
    /// </summary>
    [Test]
    [Arguments("* Fix - Added a missing null check")]
    [Arguments("* Fix - Fixed serialization of DateTimeOffset")]
    [Arguments("* Security - Added bounds checking to the reader")]
    public async Task Classify_WithSilentCategoryLabel_ClassifiesNothing(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    [Arguments("* **New feature** - Added JsonSerializer support", "NewFeatures")]
    [Arguments("* **Change** - Removed obsolete JsonConverter.GetSchema method", "BreakingChanges")]
    [Arguments("* __Change__ - Obsoleted SerializationBinder", "Deprecations")]
    [Arguments("* *Change* - Removed obsolete JsonConverter.GetSchema method", "BreakingChanges")]
    public async Task Classify_WithEmphasisedCategoryLabel_ClassifiesTheSameAsAPlainOne(
        string line,
        string expected)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(ChangelogBucket.Of(result, expected)).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("* Changed - Removed the old API")]
    [Arguments("* Fixed - Dropped support for netstandard2.0")]
    public async Task Classify_WithBreakingVerbUnderASilentLabel_StillReportsTheBreak(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("* Changed - Added a null check")]
    [Arguments("* Fix - Introduced a faster path")]
    [Arguments("* Security - Deprecated the legacy reader")]
    public async Task Classify_WithNonBreakingVerbUnderASilentLabel_StaysSilent(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    /// <summary>Reaching these would need a keyword matched mid-sentence, which the classifier never does.</summary>
    [Test]
    [Arguments("* Change - Changed StringEnumConverter.CamelCaseText to obsolete")]
    [Arguments("* Change - Reduced allocations by reusing boxed values")]
    [Arguments("* Change - Types that implement ISerializable are not serialized")]
    public async Task Classify_WithUnrecognisedLabelAndNoVerb_ClassifiesNothing(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    /// <summary>
    /// A label is one or two words. Without that bound, any category word left of a dash would count.
    /// </summary>
    [Test]
    [Arguments("* Support for the new resolver was contributed by @alice - Removed nothing")]
    [Arguments("* See the release notes for details - Removed APIs are listed there")]
    public async Task Classify_WithSentenceBeforeTheDash_DoesNotReadItAsALabel(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Classify_WithRecognisedSection_LetsTheSectionOutrankTheLabel()
    {
        var result = ChangelogClassifier.Classify(["### Fixed\n* Change - Removed the v1 endpoint"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Classify_WithObsoletedVerb_ReportsDeprecation()
    {
        var result = ChangelogClassifier.Classify(["- Obsoleted the Binder properties on JsonSerializer"]);

        await Assert.That(result.Deprecations).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithSilencedLabel_CountsItScannedButNotAsALabel()
    {
        var signals = ChangelogClassifier.Classify(["* Fix - Added a missing null check"]).Signals;

        await Assert.That(signals.LinesScanned).IsEqualTo(1);
        await Assert.That(signals.LinesClassified).IsEqualTo(0);
        await Assert.That(signals.Label).IsEqualTo(0);
    }
}
