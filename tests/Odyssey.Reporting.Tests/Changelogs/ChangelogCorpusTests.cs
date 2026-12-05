using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

/// <summary>
/// Classification over unedited excerpts of real changelogs, one per changelog style. Expectations are
/// counted by hand, not captured from output, so a wrong result can't be blessed in one keystroke.
/// </summary>
public sealed class ChangelogCorpusTests
{
    private static async Task<string> ReadFixtureAsync(string name) =>
        await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Changelogs", name));

    [Test]
    public async Task KeepAChangelog_ClassifiesBySectionAndIgnoresWrappedText()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("keep-a-changelog.md")]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(8)
            .Because("eight bullets sit under \"### Added\", nested ones included, and wrapped text is not a ninth");
        await Assert.That(result.NewFeatures).Contains(x => x.Contains("A redesigned, accessible site"));

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(4)
            .Because("one bullet sits under \"### Removed\" and three carry \"**Breaking:**\", two of them under \"### Changed\"");
        await Assert.That(result.BreakingChanges).Contains(x => x.Contains("Retired the tagline"));
        await Assert.That(result.BreakingChanges).Contains(x => x.Contains("Outdated specifics"));

        await Assert.That(result.Deprecations).IsEmpty()
            .Because("\"### Fixed\" adds nothing, and neither does the prose intro that mentions \"breaking changes\"");
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    public async Task ConventionalRelease_ClassifiesByPrefixAndSection()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("github-release-conventional.md")]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures[0]).Contains("resolve pure-ESM presets");

        await Assert.That(result.BreakingChanges).IsEmpty()
            .Because("\"### Chore\" is unknown, so its \"ci:\" bullet falls to the prefix rule, which only knows feat and \"!\"");
        await Assert.That(result.NewFeatures).DoesNotContain(x => x.Contains("install git"));
    }

    [Test]
    public async Task PlainRelease_ClassifiesTheLabelledBreakAndNothingElse()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("github-release-plain.md")]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.BreakingChanges[0]).Contains("backport");

        await Assert.That(result.NewFeatures).IsEmpty()
            .Because("the closing \"for more details about this breaking change\" has no marker, so it is prose");
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    /// <summary>
    /// The cost of reading structure only: real notes with no section, marker or prefix classify nothing,
    /// though they mention "the intended feature set".
    /// </summary>
    [Test]
    public async Task ProseRelease_ClassifiesNothing()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("release-notes-prose.md")]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.MigrationSteps).IsEmpty();
        await Assert.That(result.Signals.LinesScanned).IsGreaterThan(0);

        await Assert.That(result.Signals.Label).IsEqualTo(0)
            .Because("\"**hydration:**\" has no dash, so it is no label");
    }

    /// <summary>
    /// Every bullet is <c>* &lt;Category&gt; - …</c>. "New feature" names its category, "Fix" drops its 32
    /// bullets as <c>### Fixed</c> would, and the unknown "Change" lets the verb after it be read.
    /// </summary>
    [Test]
    public async Task CategoryLabelledRelease_ReadsTheLabelAsItsSection()
    {
        const int bulletCount = 72;
        const int provenanceCommentLines = 1;

        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("newtonsoft-category-labels.md")]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(23);
        await Assert.That(result.NewFeatures).Contains(x => x.Contains("async read support to JsonReader"));

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(7);
        await Assert.That(result.BreakingChanges)
            .Contains(x => x.EndsWith("Removed .NET 4 portable class library target from NuGet package"));

        await Assert.That(result.Deprecations).Count().IsEqualTo(5);
        await Assert.That(result.Deprecations).Contains(x => x.Contains("Obsoleted SerializationBinder"));

        await Assert.That(result.Signals.LinesScanned).IsEqualTo(bulletCount + provenanceCommentLines);
        await Assert.That(result.Signals.Label).IsEqualTo(35);
        await Assert.That(result.Signals.Verb).IsEqualTo(0)
            .Because("the label earns every classified line here, so no other signal fires");
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    /// <summary>
    /// No headings, no bullets, one change per line: the release lines are the only structure. Every break
    /// here is present tense (<c>Removes</c>, <c>Drops</c>), which counts only in such a file.
    /// </summary>
    [Test]
    public async Task BareChangelog_ReadsUnmarkedLinesAsEntries()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("fluentvalidation-bare.txt")]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(4);
        await Assert.That(result.BreakingChanges).Contains(x => x.Contains("Removes deprecated DI extensions"));
        await Assert.That(result.BreakingChanges)
            .Contains(x => x.Contains("Remove the ability to disable the root-model null check"));

        await Assert.That(result.Deprecations).Count().IsEqualTo(3);
        await Assert.That(result.Deprecations).Contains(x => x.Contains("Deprecated the Transform"));
        await Assert.That(result.Deprecations).Contains(x => x.Contains("Deprecate ScalePrecision validator"));

        await Assert.That(result.NewFeatures).Count().IsEqualTo(19);

        await Assert.That(result.MigrationSteps).IsEmpty()
            .Because("\"Fix\", \"Resolve\", \"Create\", \"Prevent\", \"Updates\" and the release lines belong to no category");
        await Assert.That(result.NewFeatures).DoesNotContain(x => x.Contains("Brazilian Portuguese"));
    }

    /// <summary>
    /// Bare release lines lift the marker rule over this whole file, yet its prose and verbs match nothing.
    /// A change that reports "Built using Cython" has gone too far.
    /// </summary>
    [Test]
    public async Task BareChangelogOfProse_ClassifiesNothing()
    {
        var result = ChangelogClassifier.Classify([await ReadFixtureAsync("lxml-bare-prose.txt")]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.MigrationSteps).IsEmpty();
        await Assert.That(result.Signals.LinesScanned).IsGreaterThan(0);
    }
}
