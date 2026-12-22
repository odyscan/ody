using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// The migration guides of big families that keep them on their docs site. Each family lists only the majors whose
/// page exists, so a newer major gives no dead link.
/// </summary>
public static class KnownMigrationGuides
{
    private const string Learn = "https://learn.microsoft.com/en-us";

    /// <summary>The known guides to <paramref name="majors"/> for packages built in the repository.</summary>
    public static IReadOnlyList<MigrationGuide> Of(GitHubRepo repository, IEnumerable<int> majors)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var name = repository.FullName.ToLowerInvariant();
        return
        [
            .. majors
                .Select(major => (Major: major, Url: UrlOf(name, major)))
                .Where(guide => guide.Url is not null)
                .Select(guide => new MigrationGuide(guide.Major, guide.Url!)),
        ];
    }

    private static string? UrlOf(string repository, int major) => (repository, major) switch
    {
        ("angular/angular" or "angular/angular-cli" or "angular/components", >= 5 and <= 22) =>
            $"https://angular.dev/update-guide?v={major - 1}.0-{major}.0&l=3",

        ("dotnet/aspnetcore", 3) => $"{Learn}/aspnet/core/migration/22-to-30",
        ("dotnet/aspnetcore", 5) => $"{Learn}/aspnet/core/migration/31-to-50",
        ("dotnet/aspnetcore", >= 6 and <= 11) => $"{Learn}/aspnet/core/migration/{major - 1}0-to-{major}0",

        ("dotnet/efcore", 3) => $"{Learn}/ef/core/what-is-new/ef-core-3.x/breaking-changes",
        ("dotnet/efcore", >= 5 and <= 11) => $"{Learn}/ef/core/what-is-new/ef-core-{major}.0/breaking-changes",

        ("dotnet/runtime", 3 or (>= 5 and <= 9)) => $"{Learn}/dotnet/core/compatibility/{major}.0",
        ("dotnet/runtime", 10 or 11) => $"{Learn}/dotnet/core/compatibility/{major}",

        _ => null,
    };
}
