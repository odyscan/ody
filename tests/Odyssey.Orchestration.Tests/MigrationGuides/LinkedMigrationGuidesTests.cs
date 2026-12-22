using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class LinkedMigrationGuidesTests
{
    private static VersionDelta Version(string version, params string[] notes) =>
        new(version, DateTime.MinValue, [.. notes.Select(n => new VersionEnrichment(ScanSourceType.GitHubReleases, n))], Metadata: null);

    private static string? UrlOf(int major, params VersionDelta[] versions) =>
        LinkedMigrationGuides.Of([major], versions).SingleOrDefault()?.Url;

    [Test]
    [Arguments(19, "See the [React 19 upgrade guide](https://react.dev/blog/2024/04/25/react-19-upgrade-guide).", "https://react.dev/blog/2024/04/25/react-19-upgrade-guide")]
    [Arguments(30, "[Upgrading from Jest 29 to 30](https://jestjs.io/docs/upgrading-to-jest30)", "https://jestjs.io/docs/upgrading-to-jest30")]
    [Arguments(12, "Upgrade guide: https://docs.automapper.org/en/latest/12.0-Upgrade-Guide.html.", "https://docs.automapper.org/en/latest/12.0-Upgrade-Guide.html")]
    [Arguments(107, "Read the **[migration guide](https://restsharp.dev/v107/)**", "https://restsharp.dev/v107/")]
    [Arguments(27, "[migration guide](https://www.i18next.com/misc/migration-guide#v26.x.x-to-v27.0.0)", "https://www.i18next.com/misc/migration-guide#v26.x.x-to-v27.0.0")]
    [Arguments(5, "[Upgrading from v4](https://example.com/upgrading)", "https://example.com/upgrading")]
    [Arguments(5, "[notes](https://example.com/2025/01/10/upgrade%20notes)", "https://example.com/2025/01/10/upgrade%20notes")]
    [Arguments(5, "[guide](https://github.com/o/r/blob/0123456789abcdef0123456789abcdef01234567/UPGRADING.md)", "https://github.com/o/r/blob/0123456789abcdef0123456789abcdef01234567/UPGRADING.md")]
    [Arguments(2, "[Redux](https://redux.js.org/usage/migrations/migrating-rtk-2)", "https://redux.js.org/usage/migrations/migrating-rtk-2")]
    [Arguments(5, "[upgrade guide ٣](https://example.com/upgrade)", "https://example.com/upgrade")]
    [Arguments(5, "[![Upgrade guide](https://img.example.com/upgrade.svg)](https://example.com/v5)", "https://example.com/v5")]
    [Arguments(5, "![upgrade dialog](https://example.com/upgrade.png) [Upgrading](https://example.com/upgrading)", "https://example.com/upgrading")]
    [Arguments(5, "[Migrating from version 4](https://example.com/migrating)", "https://example.com/migrating")]
    [Arguments(5, "[Upgrading from v3.x or v4.x](https://example.com/upgrading)", "https://example.com/upgrading")]
    [Arguments(30, "[Migrating from Jest 29 to 30](https://example.com/migrating)", "https://example.com/migrating")]
    [Arguments(4, "[Migration guide](https://example.com/migration/v4-to-v5) [upgrading](https://example.com/upgrade)", "https://example.com/upgrade")]
    [Arguments(5, "[upgrade guide](https://example.com/Upgrade_(v5)_guide)", "https://example.com/Upgrade_(v5)_guide")]
    [Arguments(5, "(see https://example.com/upgrade)", "https://example.com/upgrade")]
    [Arguments(5, "[upgrade guide](https://example.com/upgrade_)", "https://example.com/upgrade_")]
    [Arguments(5, "|https://example.com/upgrade|next|", "https://example.com/upgrade")]
    public async Task Of_NotesLinkAGuide_GivesIt(int major, string notes, string url) =>
        await Assert.That(UrlOf(major, Version($"{major}.0.0", notes))).IsEqualTo(url);

    [Test]
    [Arguments("[OpenAPI.NET v3 Upgrade Guide](https://github.com/microsoft/OpenAPI.NET/blob/main/docs/upgrade-guide-3.md)")]
    [Arguments("[EF migrations](https://example.com/ef/migrations)")]
    [Arguments("[the documentation](https://example.com/docs)")]
    [Arguments("[migration guide](http://example.com/migration)")]
    [Arguments("[migration guide](https://user:secret@example.com/migration)")]
    [Arguments("[Fix the upgrade guide](https://github.com/o/r/pull/12)")]
    [Arguments("[Fix the upgrade guide](https://github.com/o/r/issues/11)")]
    [Arguments("[Fix the upgrade guide](https://github.com/o/r/commit/abc)")]
    [Arguments("[Fix the upgrade guide](https://www.github.com/o/r/pull/11)")]
    [Arguments("[Upgrade question](https://github.com/o/r/discussions/11)")]
    [Arguments("[Upgrade commits](https://github.com/o/r/commits/main)")]
    [Arguments("[Upgrade work](https://github.com/o/r/pulls)")]
    [Arguments("![Upgrade guide](https://example.com/upgrade.png)")]
    [Arguments("[Upgrade diff](https://github.com/o/r/compare/v10.0.0...v11.0.0)")]
    [Arguments("[docs](https://github.com/fluentmigrator/fluentmigrator/blob/main/README.md)")]
    [Arguments("[docs](https://fluentmigrator.github.io/intro)")]
    public async Task Of_LinkIsNoGuideToTheMajor_GivesNone(string notes) =>
        await Assert.That(UrlOf(11, Version("11.0.0", notes))).IsNull();

    [Test]
    [Arguments("4.0.1", true)]
    [Arguments("v4.0.0", true)]
    [Arguments("4.0.0+build.5", true)]
    [Arguments("4.0.0-rc.1", false)]
    [Arguments("4.1.0", false)]
    [Arguments("3.9.0", false)]
    [Arguments("٤.0.0", false)]
    public async Task Of_ReadsOnlyTheStableReleasesOfTheMajorItself(string version, bool isRead) =>
        await Assert.That(UrlOf(4, Version(version, "[migration guide](https://example.com/migration)")) is not null)
            .IsEqualTo(isRead);

    [Test]
    public async Task Of_AddressTooLongToShow_IsDroppedNotCut()
    {
        var notes = $"[upgrade guide](https://example.com/{new string('a', VersionBounds.MaxReleaseNotesUrlLength)})";

        await Assert.That(UrlOf(5, Version("5.0.0", notes))).IsNull();
    }

    [Test]
    public async Task Of_SeveralLinks_PrefersTheOneNamingTheMajorThenTheOneLabelledGuide()
    {
        const string Tool = "[upgrade tool](https://example.com/upgrade-tool)";
        const string Guide = "[Upgrade Guide](https://example.com/upgrade)";
        const string Named = "[Upgrading to 4](https://example.com/upgrade-4)";

        await Assert.That(UrlOf(4, Version("4.0.0", $"{Tool} {Guide}"), Version("4.0.1", Named))).IsEqualTo("https://example.com/upgrade-4");
        await Assert.That(UrlOf(4, Version("4.0.0", $"{Tool} {Guide}"))).IsEqualTo("https://example.com/upgrade");
        await Assert.That(UrlOf(4, Version("4.0.0", Tool))).IsEqualTo("https://example.com/upgrade-tool");
    }

    [Test]
    public async Task Of_SeveralMajors_GivesEachItsOwn()
    {
        var guides = LinkedMigrationGuides.Of(
            [4, 5, 6],
            [Version("4.0.0", "https://example.com/upgrade-4"), Version("5.0.0"), Version("6.0.0", "https://example.com/upgrade-6")]);

        await Assert.That(guides).IsEquivalentTo(
            [new MigrationGuide(4, "https://example.com/upgrade-4"), new MigrationGuide(6, "https://example.com/upgrade-6")]);
    }
}
