using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

public sealed class ChangelogClassifierTests
{
    /// <summary>A keyword away from the position that makes it structural classifies nothing.</summary>
    [Test]
    [Arguments("Fixed a new edge case")]
    [Arguments("- Fixed a new edge case in the parser")]
    [Arguments("Reworked the internals; nothing added to the public API")]
    [Arguments("* fix: handle a new edge case")]
    [Arguments("Renamed the deprecated-in-favor helper")]
    [Arguments("- Documented why the upgrade path is unnecessary")]
    [Arguments("This release contains no breaking change")]
    [Arguments("- Documented the breaking changes policy")]
    [Arguments("see [Breaking Changes](#breaking-changes) below for the full list")]
    [Arguments("- Fixed parsing of the BREAKING CHANGE: footer")]
    [Arguments("Breaking changes: none")]
    [Arguments("- **Breaking:** none")]
    [Arguments("- *Breaking:* none")]
    [Arguments("- _Breaking:_ n/a")]
    [Arguments("- _internal_name was renamed")]
    [Arguments("Removed APIs are documented in the migration guide.")]
    [Arguments("New users should read the getting-started guide first.")]
    [Arguments("No manual intervention is required for this upgrade")]
    [Arguments("- Documented why no action required is the common case")]
    public async Task Classify_WithKeywordInProse_ClassifiesNothing(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.Deprecations).IsEmpty();
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    [Arguments("### Major Changes", true)]
    [Arguments("## Major change", true)]
    [Arguments("## 💥 Major changes", true)]
    [Arguments("## **Major Changes**", true)]
    [Arguments("## Major features", false)]
    [Arguments("## Major", false)]
    [Arguments("## Notes on major changes", false)]
    public async Task Classify_UnderAMajorChangesHeading_ListsBreakingChanges(string heading, bool breaking)
    {
        var result = ChangelogClassifier.Classify([$"{heading}\n\n- The client takes an options object"]);

        await Assert.That(result.BreakingChanges.Length).IsEqualTo(breaking ? 1 : 0);
    }

    [Test]
    [Arguments("### Breaking Changes")]
    [Arguments("### Major Changes")]
    public async Task Classify_InstructionListedUnderABreakingHeading_IsABreakingChange(string heading)
    {
        var result = ChangelogClassifier.Classify([$"{heading}\n- You must replace the legacy router\n\nYou must read this."]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["You must replace the legacy router"]);
        await Assert.That(result.MigrationSteps).IsEquivalentTo(["You must read this."])
            .Because("only a section's list items are its entries");
    }

    [Test]
    public async Task ClassifyVersion_StubThenNotesWithoutABreak_TakesTheBreaksOfTheThirdAndCountsEveryLine()
    {
        var result = ChangelogClassifier.ClassifyVersion(
            ["See CHANGELOG.md.", "- Added a retry policy", "### Removed\n- The v1 endpoint", "### Removed\n- Never read"]);

        await Assert.That(result.NewFeatures).IsEquivalentTo(["Added a retry policy"]);
        await Assert.That(result.BreakingChanges).IsEquivalentTo(["The v1 endpoint"]);
        await Assert.That(result.Signals.LinesScanned).IsEqualTo(3);
        await Assert.That(result.Signals.LinesClassified).IsEqualTo(2);
    }

    [Test]
    public async Task ClassifyVersion_WeakNotes_AddNoBreaksToBetterNotes()
    {
        string[] notes = ["### Features Added\n- Batch receive", "## 7.20.0\n- Fix\n## 1.0.0\n### Breaking Changes\n- Renamed the client"];

        var result = ChangelogClassifier.ClassifyVersion(notes, weakNotes: 1);

        await Assert.That(result.BreakingChanges).IsEmpty()
            .Because("registry notes can hold the package's whole history, whose breaks are not this version's");
        await Assert.That(result.NewFeatures).IsEquivalentTo(["Batch receive"]);
    }

    [Test]
    public async Task ClassifyVersion_WeakNotesAfterAStub_AreTheVersionsNotes()
    {
        var result = ChangelogClassifier.ClassifyVersion(
            ["See the package page.", "### Removed\n- The v1 endpoint"], weakNotes: 1);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["The v1 endpoint"]);
    }

    [Test]
    public async Task Classify_WithKeepAChangelogSections_ClassifiesBySection()
    {
        var document = """
            ### Added
            - Support for parallel scans

            ### Deprecated
            - The legacy resolver

            ### Removed
            - The v1 endpoint

            ### Changed
            - The default timeout is now 30s

            ### Fixed
            - Added a missing null check
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures[0]).Contains("Support for parallel scans");
        await Assert.That(result.Deprecations).Count().IsEqualTo(1);
        await Assert.That(result.Deprecations[0]).Contains("legacy resolver");
        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.BreakingChanges[0]).Contains("v1 endpoint");
    }

    [Test]
    public async Task Classify_WithHeaderlessBullets_UsesVerbPosition()
    {
        var document = """
            - Added a retry policy
            - Removed the v1 endpoint
            - Deprecated the legacy resolver
            - Fixed a crash when the manifest is empty
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.Deprecations).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithConventionalCommitPrefixes_ClassifiesByPrefix()
    {
        var document = """
            ## What's Changed
            * feat: add retry support by @alice in https://github.com/o/r/pull/12
            * feat(api)!: rename foo() by @bob in https://github.com/o/r/pull/13
            * fix!: drop Node 18 support by @carol in https://github.com/o/r/pull/14
            * fix: handle a new edge case by @dave in https://github.com/o/r/pull/15
            * chore: bump deps by @erin in https://github.com/o/r/pull/16
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures[0]).Contains("add retry support");
        await Assert.That(result.BreakingChanges).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Classify_WithExplicitBreakingMarker_ClassifiesBreakingUnderAnySection()
    {
        var document = """
            ### Fixed
            - BREAKING CHANGE: the retry callback signature moved to ValueTask
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("* **[BREAKING]** backport the unsafe-checkout guard to v6")]
    [Arguments("- **Breaking:** Retired the old tagline")]
    [Arguments("- *Breaking:* Commander 15 requires Node.js v22.12.0 or higher")]
    [Arguments("- _Breaking:_ migrated the implementation to ESM")]
    [Arguments("- BREAKING-CHANGE: the retry callback signature moved")]
    [Arguments("- [**BREAKING**] `--testPathPattern` is now `--testPathPatterns`")]
    [Arguments("- `[jest-config]` [**BREAKING**] Add `mts` and `cts` to default `moduleFileExtensions` config")]
    [Arguments("- `[@jest/core, @jest/test-sequencer]` [**BREAKING**] Exposes `globalConfig` to `TestSequencer`")]
    [Arguments("- `[*]` [**BREAKING**] Upgrade to `glob@10`")]
    public async Task Classify_WithLabelledBreak_ClassifiesBreaking(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("- `[jest-config]` Explain the [**BREAKING**] tag in the changelog")]
    [Arguments("- `[jest-config]` Fix a typo")]
    [Arguments("- `moduleFileExtensions` [**BREAKING**] is a tag we use")]
    public async Task Classify_WithNoMarkerRightAfterThePackageTag_ClassifiesNothing(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    [Arguments("- *Removed* the v1 endpoint", "BreakingChanges")]
    [Arguments("- _Removed_ the v1 endpoint", "BreakingChanges")]
    [Arguments("- __Removed__ the v1 endpoint", "BreakingChanges")]
    [Arguments("- _Action required_: rotate the keys", "MigrationSteps")]
    [Arguments("- *Action required*: rotate the keys", "MigrationSteps")]
    public async Task Classify_WithItalicVerbOrInstruction_ClassifiesTheSameAsBold(string line, string expected)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(ChangelogBucket.Of(result, expected)).Count().IsEqualTo(1);
    }

    /// <summary>commander's 15.0.0 shape: an italic marker under a heading the classifier must know.</summary>
    [Test]
    public async Task Classify_WithItalicMarkerUnderDeletedHeading_ReportsOneBreak()
    {
        var result = ChangelogClassifier.Classify(
            ["### Deleted\n- *Breaking:* removed deprecated export of `commander/esm.mjs`"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithBoldPseudoHeading_DoesNotTreatItAsAnEntry()
    {
        var result = ChangelogClassifier.Classify(["**Removed**\n- The v1 endpoint"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Classify_WithMarkerUnderASection_LetsOnlyTheMarkerClaimTheLine()
    {
        var result = ChangelogClassifier.Classify(["## Upgrading\n- BREAKING CHANGE: the adapter was renamed"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    public async Task Classify_WithWrappedBullet_DoesNotCountTheRemainderAsAChange()
    {
        var document = """
            ### Added
            - New guidance answering long-standing community questions:
              where upgrade steps belong; choosing between Changed and Fixed
            - A redesigned, accessible site
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Classify_WithUnknownSubsection_KeepsTheSectionAboveIt()
    {
        var document = """
            ### Removed
            #### API
            - The legacy endpoint
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithUnknownSiblingSection_DropsThePreviousSection()
    {
        var document = """
            ### Removed
            ### Internal
            - Tidied up the logging
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Classify_WithBangPrefixUnderAFeatureSection_ReportsBreaking()
    {
        var document = """
            ### Features
            * feat(api)!: rename foo() to bar()
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    public async Task Classify_WithFencedBlock_IgnoresItsContents()
    {
        var document = """
            ### Removed
            - The v1 endpoint

            ```diff
            ### Added
            - removed the old shim
            ```
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    [Arguments("### New Features\n- Support for parallel scans", "NewFeatures")]
    [Arguments("### Deprecations\n- The legacy resolver", "Deprecations")]
    [Arguments("## Changes\n- Removed the v1 endpoint", "BreakingChanges")]
    [Arguments("### Deleted\n- The esm.mjs export", "BreakingChanges")]
    public async Task Classify_WithSectionNameVariants_ClassifiesTheBullet(string document, string expected)
    {
        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(ChangelogBucket.Of(result, expected)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithBugFixesSection_ClassifiesNothing()
    {
        var result = ChangelogClassifier.Classify(["### Bug Fixes\n- Added a missing null check"]);

        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    public async Task Classify_WithMigrationSection_ReportsMigrationSteps()
    {
        var document = """
            ## Upgrading
            - Replace calls to foo() with bar()
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.MigrationSteps).Count().IsEqualTo(1);
        await Assert.That(result.MigrationSteps[0]).Contains("Replace calls to foo()");
    }

    [Test]
    public async Task Classify_WithExplicitImperative_ReportsMigrationStepAnywhere()
    {
        var result = ChangelogClassifier.Classify(["- Action required: regenerate your API tokens"]);

        await Assert.That(result.MigrationSteps).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("- Upgraded the bundled zlib to 1.3")]
    [Arguments("- Migrated the test suite to TUnit")]
    public async Task Classify_WithBareMigrationKeyword_ClassifiesNothing(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    public async Task Classify_WithBreakingChange_DoesNotAlsoReportMigrationStep()
    {
        var result = ChangelogClassifier.Classify(["### Removed\n- The v1 endpoint"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.MigrationSteps).IsEmpty();
    }

    [Test]
    public async Task Classify_WithMultipleDocuments_DoesNotLeakSectionState()
    {
        var withTrailingSection = "### Removed\n- The v1 endpoint";
        var withoutHeader = "- Tidied up the internal logging";

        var result = ChangelogClassifier.Classify([withTrailingSection, withoutHeader]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.BreakingChanges[0]).Contains("v1 endpoint");
    }

    [Test]
    public async Task Classify_WithRepeatedLines_Deduplicates()
    {
        var result = ChangelogClassifier.Classify(["- Added a retry policy", "- Added a retry policy"]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_WithNoDocuments_ReturnsEmpty()
    {
        var result = ChangelogClassifier.Classify([]);

        await Assert.That(result.NewFeatures).IsEmpty();
        await Assert.That(result.Signals.LinesScanned).IsEqualTo(0);
    }

    [Test]
    public async Task Classify_CountsTheSignalThatFired()
    {
        var document = """
            ### Added
            - Support for parallel scans
            """;

        var result = ChangelogClassifier.Classify([document, "- Added a retry policy", "* feat: add tracing"]);

        await Assert.That(result.Signals.Section).IsEqualTo(1);
        await Assert.That(result.Signals.Verb).IsEqualTo(1);
        await Assert.That(result.Signals.Conventional).IsEqualTo(1);
        await Assert.That(result.Signals.LinesClassified).IsEqualTo(3);
        await Assert.That(result.Signals.LinesScanned).IsEqualTo(3);
    }

    [Test]
    public async Task Classify_CountsOneSignalPerClassifiedLine()
    {
        var document = """
            ### Removed
            - The v1 endpoint
            - BREAKING CHANGE: the adapter was renamed
            """;

        var signals = ChangelogClassifier
            .Classify([document, "- Action required: regenerate your API tokens", "- Added a retry policy", "* feat: add tracing"])
            .Signals;

        await Assert.That(
                signals.Section + signals.BreakingMarker + signals.Imperative
                + signals.Verb + signals.Conventional + signals.Label + signals.BareVerb)
            .IsEqualTo(signals.LinesClassified)
            .Because("a classified line is claimed by exactly one signal");
        await Assert.That(signals.BreakingMarker).IsEqualTo(1);
        await Assert.That(signals.Imperative).IsEqualTo(1);
    }

    /// <summary>
    /// Under tr-TR, <c>ToLower</c> folds 'I' to 'ı', so a culture-sensitive lower-casing in the section or
    /// verb table would stop "FIXED" and "IMPLEMENTED" matching. The regex test below can't see that.
    /// </summary>
    [Test]
    public async Task Classify_UnderATurkishCulture_ClassifiesTheSameWay()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            var result = ChangelogClassifier.Classify(
                ["### FIXED\n- Added a missing null check", "- IMPLEMENTED the incremental scanner"]);

            await Assert.That(result.NewFeatures).Count().IsEqualTo(1);
            await Assert.That(result.NewFeatures[0]).Contains("incremental scanner");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Test]
    public async Task Classify_WithLowerCaseVerb_StillClassifies()
    {
        var document = """
            - implemented the incremental scanner
            - introduced the interactive prompt
            - Action required: reindex the catalog
            """;

        var result = ChangelogClassifier.Classify([document]);

        await Assert.That(result.NewFeatures).Count().IsEqualTo(2)
            .Because("'i' against 'I' is the pair a Turkish locale treats as two letters");
        await Assert.That(result.MigrationSteps).Count().IsEqualTo(1);
    }

    /// <summary>
    /// Reads the options instead of switching culture: <c>[GeneratedRegex]</c> instances are built once
    /// per process, so a culture switch would pass whether or not the flag is set.
    /// </summary>
    [Test]
    public async Task CaseInsensitiveRegexes_AreCultureInvariant()
    {
        var caseInsensitive = typeof(ChangelogClassifier)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(method => method.GetCustomAttribute<GeneratedRegexAttribute>() is not null)
            .Select(method => (method.Name, Regex: (Regex)method.Invoke(null, null)!))
            .Where(candidate => candidate.Regex.Options.HasFlag(RegexOptions.IgnoreCase))
            .ToArray();

        await Assert.That(caseInsensitive).IsNotEmpty();

        foreach (var (name, regex) in caseInsensitive)
        {
            await Assert.That(regex.Options.HasFlag(RegexOptions.CultureInvariant))
                .IsTrue()
                .Because($"{name} matches case-insensitively, so its casing must not follow the host culture");
        }
    }
}
