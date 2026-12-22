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
    public async Task Of_KnownFamily_GivesThePageOfTheMajor(string repository, int major, string url)
    {
        var guides = KnownMigrationGuides.Of(GitHubRepo.Parse(repository)!, [major]);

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
    public async Task Of_NoKnownPage_GivesNone(string repository, int major) =>
        await Assert.That(KnownMigrationGuides.Of(GitHubRepo.Parse(repository)!, [major])).IsEmpty();
}
