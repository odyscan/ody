using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

public sealed class ChangelogClassifierBreakingEntryTests
{
    [Test]
    [Arguments("- `[jest-config]` [**BREAKING**] Add `mts` and `cts` to default `moduleFileExtensions` config")]
    [Arguments("- `[@jest/core, @jest/test-sequencer]` [**BREAKING**] Exposes `globalConfig` to `TestSequencer`")]
    [Arguments("- `[*]` [**BREAKING**] Upgrade to `glob@10`")]
    [Arguments("- [jest-mock] [**BREAKING**] Rename the mock types")]
    [Arguments("- `[jest-cli]` **BREAKING:** `--testPathPattern` is now `--testPathPatterns`")]
    [Arguments("  - [**BREAKING**] `--testPathPattern` is now `--testPathPatterns`")]
    public async Task Classify_MarkerFirstOrAfterAPackageTag_ListsABreakingChange(string line)
    {
        var result = ChangelogClassifier.Classify([$"### Features\n\n{line}"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
        await Assert.That(result.NewFeatures).IsEmpty();
    }

    [Test]
    [Arguments("- `[docs]` Explain the [**BREAKING**] marker")]
    [Arguments("- `[docs]` Breaking changes: none")]
    [Arguments("- See `[jest-config]` [**BREAKING**] entries below")]
    [Arguments("- [docs] [Breaking Changes](#breaking)")]
    [Arguments("- [Breaking Changes](#breaking)")]
    public async Task Classify_MarkerLaterInTheSentence_ListsNoBreakingChange(string line)
    {
        var result = ChangelogClassifier.Classify([line]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    [Arguments("Remove additional markdown files from tarball")]
    [Arguments("Removed the documentation")]
    [Arguments("Remove legacy `docs/` (thanks @alice)")]
    [Arguments("Drop old unit tests.")]
    [Arguments("Removes docs, tests and examples from the npm package")]
    [Arguments("Remove unused .editorconfig file (thanks @bob)")]
    [Arguments("Remove README.md from the package")]
    [Arguments("Remove legacy tests ([d8c310e](https://github.com/o/r/commit/d8c310e))")]
    [Arguments("Remove old examples by @alice in https://github.com/o/r/pull/12")]
    [Arguments("**Removed** test files")]
    public async Task Classify_RemovalOfFilesOutsideTheApi_ListsNoBreakingChange(string entry)
    {
        var result = ChangelogClassifier.Classify([$"2.8.6 / 2026-01-22\n==================\n\n  * {entry}"]);

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    [Arguments("Remove the foo option")]
    [Arguments("Drop support for Node.js 16")]
    [Arguments("Remove the docs option")]
    [Arguments("Remove `docs`")]
    [Arguments("Remove docs.render()")]
    [Arguments("Remove test helpers")]
    [Arguments("Remove UMD build files")]
    [Arguments("Remove build files")]
    [Arguments("Remove .eslintrc")]
    [Arguments("Remove .gitignore from the default ignore paths")]
    [Arguments("Remove tests and the foo option")]
    [Arguments("Remove tests; rename `foo` to `bar`")]
    [Arguments("Remove tests for Node 8 and require Node 10")]
    [Arguments("Remove docs (and the foo option)")]
    [Arguments("Remove documentation: the foo option is gone")]
    [Arguments("Remove docs()")]
    [Arguments("Remove docs(options)")]
    [Arguments("Remove examples[0]")]
    [Arguments("Remove tests for Node.js 8, drop Node.js 8 support")]
    [Arguments("Remove documentation. Removed the v1 endpoint")]
    [Arguments("Remove `bin/_mocha` and convert entry points to ESM")]
    public async Task Classify_RemovalThatCanBreakACaller_ListsABreakingChange(string entry)
    {
        var result = ChangelogClassifier.Classify([$"2.0.0 / 2026-01-22\n==================\n\n  * {entry}"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Classify_RemovalWithAVeryLongRunOfSpaces_StaysABreakingChange()
    {
        var result = ChangelogClassifier.Classify([$"- Removed{new string(' ', 20_000)}z"]);

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1)
            .Because("a line from a changelog must not run a pattern into its timeout, which would cost the package its report");
    }

    [Test]
    public async Task Classify_FixLabelOverRemovedTests_ListsNoBreakingChange()
    {
        var result = ChangelogClassifier.Classify(["* Fix - Removed the unused tests", "* Fix - Removed the old API"]);

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["Fix - Removed the old API"]);
    }
}
