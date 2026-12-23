using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class MigrationGuideListingTests
{
    private const string Blob = "https://github.com/owner/repo/blob/HEAD/";

    private static MigrationGuideListing Query { get; } = Listing(
        ["query-core", "react-query", "react-query-devtools", "solid-query", "svelte-query", "vue-query"],
        (4, "docs/framework/react/guides/migrating-to-react-query-4.md"),
        (5, "docs/framework/react/guides/migrating-to-v5.md"),
        (5, "docs/framework/vue/guides/migrating-to-v5.md"),
        (6, "docs/framework/svelte/migrate-from-v5-to-v6.md"));

    private static MigrationGuideListing MuiX { get; } = Listing(
        ["x-charts", "x-charts-pro", "x-data-grid", "x-data-grid-pro", "x-date-pickers", "x-license", "x-tree-view"],
        (8, "docs/data/migration/migration-charts-v8/migration-charts-v8.md"),
        (8, "docs/data/migration/migration-data-grid-v8/migration-data-grid-v8.md"),
        (8, "docs/data/migration/migration-pickers-v8/migration-pickers-v8.md"),
        (8, "docs/data/migration/migration-tree-view-v8/migration-tree-view-v8.md"));

    private static MigrationGuideListing MaterialUi { get; } = Listing(
        ["mui-icons-material", "mui-material", "mui-system", "mui-utils"],
        (7, "docs/data/material/migration/upgrade-to-v7/upgrade-to-v7.md"),
        (7, "docs/data/system/migration/upgrade-to-v7/upgrade-to-v7.md"));

    private static MigrationGuideListing Next { get; } = Listing(
        [
            "create-next-app", "eslint-config-next", "eslint-plugin-internal", "eslint-plugin-next", "font",
            "next-bundle-analyzer", "next-codemod", "next-env", "next-mcp", "next-mdx", "next-playwright",
            "next-plugin-storybook", "next-polyfill-module", "next-polyfill-nomodule", "next-routing", "next-rspack",
            "next-swc", "next", "react-refresh-utils", "third-parties", "tracing-napi",
        ],
        (16, "docs/01-app/02-guides/upgrading/version-16.mdx"),
        (16, "docs/02-pages/02-guides/upgrading/version-16.mdx"));

    private static MigrationGuideListing Mdx { get; } = Listing(
        ["esbuild", "loader", "mdx", "node-loader", "preact", "react", "remark-mdx", "rollup", "vue"],
        (3, "docs/migrating/v3.mdx"));

    private static MigrationGuideListing Listing(string[] packageFolders, params (int Major, string Path)[] guides) =>
        new([.. guides.Select(g => new MigrationGuide(g.Major, Blob + g.Path))], packageFolders);

    public static IEnumerable<Func<(MigrationGuideListing Listing, string Package, string[] Guides)>> Repositories() =>
    [
        () => (Query, "@tanstack/react-query", ["react/guides/migrating-to-react-query-4.md", "react/guides/migrating-to-v5.md"]),
        () => (Query, "@tanstack/react-query-devtools", ["react/guides/migrating-to-react-query-4.md", "react/guides/migrating-to-v5.md"]),
        () => (Query, "@tanstack/vue-query", ["vue/guides/migrating-to-v5.md"]),
        () => (Query, "@tanstack/svelte-query", ["svelte/migrate-from-v5-to-v6.md"]),
        () => (Query, "@tanstack/solid-query", []),
        () => (MuiX, "@mui/x-data-grid", ["migration-data-grid-v8.md"]),
        () => (MuiX, "@mui/x-data-grid-pro", ["migration-data-grid-v8.md"]),
        () => (MuiX, "@mui/x-date-pickers", ["migration-pickers-v8.md"]),
        () => (MuiX, "@mui/x-charts", ["migration-charts-v8.md"]),
        () => (MaterialUi, "@mui/material", ["material/migration/upgrade-to-v7/upgrade-to-v7.md"]),
        () => (MaterialUi, "@mui/system", ["system/migration/upgrade-to-v7/upgrade-to-v7.md"]),
        () => (Next, "next", ["01-app/02-guides/upgrading/version-16.mdx"]),
        () => (Mdx, "@mdx-js/react", ["docs/migrating/v3.mdx"]),
    ];

    [Test]
    [MethodDataSource(nameof(Repositories))]
    public async Task For_PicksThePackagesOwnGuides(MigrationGuideListing listing, string package, string[] guides)
    {
        var picked = listing.For(package).Select(g => g.Url).ToArray();

        await Assert.That(picked.Length).IsEqualTo(guides.Length).Because(string.Join(", ", picked));
        foreach (var (url, ending) in picked.Zip(guides))
        {
            await Assert.That(url).EndsWith(ending);
        }
    }

    [Test]
    [Arguments("docs", "docs/migrating-to-v5.md")]
    [Arguments("cli", "docs/migrating-to-v5.md")]
    [Arguments("widget", "docs/widget/migrating-to-v5.md")]
    [Arguments("head", "docs/migrating-to-v5.md")]
    [Arguments("upgrade", "docs/upgrade/v5.md")]
    [Arguments("migrate", "docs/migrate-from-v4-to-v5.md")]
    [Arguments("v5", "docs/migrating-to-v5.md")]
    public async Task For_PathThatNamesNoOtherPackage_IsPicked(string otherFolder, string path)
    {
        var listing = Listing(["widget", otherFolder], (5, path));

        await Assert.That(listing.For("widget")).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("x-data-grid", "docs/data/migration/migration-charts-v8.md")]
    [Arguments("widget", "docs/Tree%20View/migrating-to-v8.md")]
    public async Task For_PathThatNamesOnlyAnotherPackage_IsLeftOut(string package, string path)
    {
        var listing = Listing(["x-charts", "x-data-grid", "x-tree-view", "widget"], (8, path));

        await Assert.That(listing.For(package)).IsEmpty();
    }

    [Test]
    public async Task For_UnknownPackageFolders_PrefersTheGuideThatNamesThePackage()
    {
        var listing = Listing([], (5, "docs/b/migrating-to-v5.md"), (5, "docs/widget/migrating-to-v5.md"));

        await Assert.That(listing.For("widget")).IsEquivalentTo([new MigrationGuide(5, Blob + "docs/widget/migrating-to-v5.md")]);
    }
}
