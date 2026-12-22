using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class KnownMigrationGuidesTests
{
    private const string Learn = "https://learn.microsoft.com/en-us/";

    [Test]
    [Arguments("angular/angular", 17, "https://angular.dev/update-guide?v=16.0-17.0&l=3")]
    [Arguments("Angular/Components", 22, "https://angular.dev/update-guide?v=21.0-22.0&l=3")]
    [Arguments("angular/angular-cli", 5, "https://angular.dev/update-guide?v=4.0-5.0&l=3")]
    [Arguments("dotnet/aspnetcore", 3, Learn + "aspnet/core/migration/22-to-30")]
    [Arguments("dotnet/aspnetcore", 5, Learn + "aspnet/core/migration/31-to-50")]
    [Arguments("dotnet/aspnetcore", 6, Learn + "aspnet/core/migration/50-to-60")]
    [Arguments("dotnet/aspnetcore", 11, Learn + "aspnet/core/migration/100-to-110")]
    [Arguments("dotnet/aspnetcore", 10, Learn + "aspnet/core/migration/90-to-100")]
    [Arguments("dotnet/efcore", 3, Learn + "ef/core/what-is-new/ef-core-3.x/breaking-changes")]
    [Arguments("dotnet/efcore", 5, Learn + "ef/core/what-is-new/ef-core-5.0/breaking-changes")]
    [Arguments("dotnet/efcore", 11, Learn + "ef/core/what-is-new/ef-core-11.0/breaking-changes")]
    [Arguments("dotnet/efcore", 10, Learn + "ef/core/what-is-new/ef-core-10.0/breaking-changes")]
    [Arguments("dotnet/runtime", 3, Learn + "dotnet/core/compatibility/3.0")]
    [Arguments("dotnet/runtime", 5, Learn + "dotnet/core/compatibility/5.0")]
    [Arguments("dotnet/runtime", 11, Learn + "dotnet/core/compatibility/11")]
    [Arguments("dotnet/runtime", 9, Learn + "dotnet/core/compatibility/9.0")]
    [Arguments("dotnet/runtime", 10, Learn + "dotnet/core/compatibility/10")]
    [Arguments("vitejs/vite", 8, "https://v8.vite.dev/guide/migration")]
    [Arguments("mui/material-ui", 5, "https://mui.com/material-ui/migration/migration-v4/")]
    [Arguments("mui/material-ui", 9, "https://mui.com/material-ui/migration/upgrade-to-v9/")]
    [Arguments("facebook/react", 19, "https://react.dev/blog/2024/04/25/react-19-upgrade-guide")]
    [Arguments("react/react", 19, "https://react.dev/blog/2024/04/25/react-19-upgrade-guide")]
    [Arguments("Particular/NServiceBus", 10, "https://docs.particular.net/nservicebus/upgrades/9to10/")]
    public async Task Of_KnownFamily_GivesThePageOfTheMajor(string repository, int major, string url)
    {
        var guides = KnownMigrationGuides.Of(GitHubRepo.Parse(repository)!, "vite", [major]);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(major, url)]);
    }

    [Test]
    [Arguments("angular/angular", 4)]
    [Arguments("angular/angular", 23)]
    [Arguments("angular/angularfire", 17)]
    [Arguments("dotnet/aspnetcore", 4)]
    [Arguments("dotnet/aspnetcore", 12)]
    [Arguments("dotnet/efcore", 2)]
    [Arguments("dotnet/efcore", 4)]
    [Arguments("dotnet/efcore", 12)]
    [Arguments("dotnet/runtime", 4)]
    [Arguments("dotnet/runtime", 12)]
    [Arguments("dotnet/reactive", 6)]
    [Arguments("mui/material-ui", 8)]
    public async Task Of_NoKnownPage_GivesNone(string repository, int major) =>
        await Assert.That(KnownMigrationGuides.Of(GitHubRepo.Parse(repository)!, "vite", [major])).IsEmpty();

    [Test]
    public async Task All_EveryEntry_NamesARepositoryAndAnHttpsPage()
    {
        await Assert.That(KnownMigrationGuides.All).IsNotEmpty();
        using (Assert.Multiple())
        {
            foreach (var ((repository, major), guide) in KnownMigrationGuides.All)
            {
                await Assert.That(GitHubRepo.Parse(repository)?.FullName).IsEqualTo(repository);
                await Assert.That(guide.Url).StartsWith("https://").And.DoesNotContain("{")
                    .Because($"{repository} {major} needs a full address, with only {{major}} and {{previous}} to fill in");
            }
        }
    }

    [Test]
    [Arguments("vitejs/vite", "vite", 8, true)]
    [Arguments("vitejs/vite", "Vite", 8, true)]
    [Arguments("vitejs/vite", "create-vite", 8, false)]
    [Arguments("eslint/eslint", "@eslint/js", 10, true)]
    [Arguments("eslint/eslint", "eslint-config-eslint", 10, false)]
    [Arguments("reduxjs/redux-toolkit", "@rtk-query/codegen-openapi", 2, false)]
    [Arguments("withastro/astro", "astro", 7, true)]
    [Arguments("withastro/astro", "@astrojs/react", 5, false)]
    [Arguments("sveltejs/kit", "@sveltejs/adapter-node", 3, false)]
    public async Task Of_EntryWithPackages_GivesItsGuideOnlyToThem(string repository, string package, int major, bool given)
    {
        var guides = KnownMigrationGuides.Of(GitHubRepo.Parse(repository)!, package, [major]);

        await Assert.That(guides.Count).IsEqualTo(given ? 1 : 0);
    }

    [Test]
    [Arguments("8-7")]
    [Arguments("8-3")]
    [Arguments("7-7")]
    [Arguments("3-5-8")]
    [Arguments("5-")]
    [Arguments("5 - 7")]
    [Arguments("v5")]
    [Arguments("")]
    public async Task Parse_BadRange_NamesTheRepositoryAndTheRange(string range)
    {
        var json = $$"""[{ "repositories": ["some/repo"], "guides": { "{{range}}": "https://example.com" } }]""";

        await Assert.That(() => KnownMigrationGuides.Parse(json)).Throws<FormatException>()
            .WithMessageContaining($"some/repo \"{range}\"");
    }

    [Test]
    [Arguments("""[{ "repositories": ["some/repo"], "guides": { "3": null } }]""", "some/repo")]
    [Arguments("""[{ "repositories": ["some/repo"], "guides": {} }]""", "some/repo")]
    [Arguments("""[{ "repositories": ["some/repo"], "packages": [], "guides": { "3": "https://example.com" } }]""", "some/repo")]
    [Arguments("""[{ "repositories": [], "guides": { "3": "https://example.com" } }]""", "https://example.com")]
    public async Task Parse_EmptyPart_NamesTheEntry(string json, string named) =>
        await Assert.That(() => KnownMigrationGuides.Parse(json)).Throws<FormatException>().WithMessageContaining(named);
}
