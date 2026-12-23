using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class MigrationGuidePathsTests
{
    private static readonly string[] NextJs =
    [
        "UPGRADING.md",
        "docs/01-app/02-guides/migrating/app-router-migration.mdx",
        "docs/01-app/02-guides/upgrading/codemods.mdx",
        "docs/01-app/02-guides/upgrading/version-15.mdx",
        "docs/01-app/02-guides/upgrading/version-16.mdx",
        "docs/02-pages/02-guides/upgrading/version-16.mdx",
        "docs/02-pages/02-guides/upgrading/version-9.mdx",
        "errors/next-image-upgrade-to-13.mdx",
        "evals/next-upgrade/apps/member-dashboard/next-15/README.md",
        "packages/next/src/lib/upgrade/different-major.md",
        "packages/next/src/lib/upgrade/version-17.ts",
    ];

    [Test]
    public async Task Candidates_NextJsPaths_KeepsTheGuidesUnderDocsShortestFirst()
    {
        var picked = MigrationGuidePaths.Candidates(NextJs);

        await Assert.That(picked).IsEquivalentTo(
        [
            (9, "docs/02-pages/02-guides/upgrading/version-9.mdx"),
            (15, "docs/01-app/02-guides/upgrading/version-15.mdx"),
            (16, "docs/01-app/02-guides/upgrading/version-16.mdx"),
            (16, "docs/02-pages/02-guides/upgrading/version-16.mdx"),
            ((int?)null, "UPGRADING.md"),
        ]).Because("guides under docs/ win over errors/ and evals/");
    }

    [Test]
    [Arguments("docs/source/12.0-Upgrade-Guide.md", 12)]
    [Arguments("docs/upgrading-to-v8.md", 8)]
    [Arguments("docs/_pages/upgradingtov8.md", 8)]
    [Arguments("UPGRADING-3.md", 3)]
    [Arguments("docs/migrating-from-4-to-5.rst", 5)]
    [Arguments("docs/migration/v6.adoc", 6)]
    [Arguments("docs/upgrade-to-v7/index.md", 7)]
    public async Task Candidates_NamesTheMajorNextToTheKeyword(string path, int major)
    {
        var picked = MigrationGuidePaths.Candidates([path]);

        await Assert.That(picked).IsEquivalentTo([((int?)major, path)]);
    }

    [Test]
    [Arguments("docs/source/8.1.1-Upgrade-Guide.md")]
    [Arguments("docs/upgrading/version-16.ts")]
    [Arguments("src/db/migrations/0001-init.md")]
    [Arguments("docs/guides/animations/migration.md")]
    [Arguments("docs/next-upgrade/apps/next-15/README.md")]
    public async Task Candidates_LeavesOutWhatIsNotAMajorsGuide(string path)
    {
        var picked = MigrationGuidePaths.Candidates([path]);

        await Assert.That(picked).IsEmpty()
            .Because("a minor's guide, a code file, a nested untied guide and a number away from the keyword name no major's guide");
    }

    [Test]
    public async Task Candidates_TiedGuidesOutsideDocs_CountWhenNoneIsUnderDocs()
    {
        var picked = MigrationGuidePaths.Candidates(["guides/upgrading-to-v8.md", "MIGRATION.md", "docs/MIGRATING.md"]);

        await Assert.That(picked).IsEquivalentTo(
        [
            ((int?)8, "guides/upgrading-to-v8.md"),
            ((int?)null, "MIGRATION.md"),
            ((int?)null, "docs/MIGRATING.md"),
        ]);
    }
}
