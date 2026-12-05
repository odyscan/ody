using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Tests.Scanner;

public sealed class ScanSourceTypeExtensionsTests
{
    [Test]
    [Arguments(ScanSourceType.NuGet, "nuget")]
    [Arguments(ScanSourceType.Npm, "npm")]
    [Arguments(ScanSourceType.GitHubReleases, "github-releases")]
    [Arguments(ScanSourceType.Changelog, "changelog")]
    [Arguments(ScanSourceType.Rss, "rss")]
    [Arguments(ScanSourceType.OpenApiSpec, "openapi-spec")]
    [Arguments(ScanSourceType.Blog, "blog")]
    [Arguments(ScanSourceType.Custom, "custom")]
    public async Task Word_IsTheKebabCaseWord(ScanSourceType type, string word)
    {
        await Assert.That(type.Word).IsEqualTo(word);
    }

    [Test]
    public async Task FromWord_ReadsBackEveryWord()
    {
        foreach (var type in Enum.GetValues<ScanSourceType>())
        {
            await Assert.That(ScanSourceType.FromWord(type.Word)).IsEqualTo(type);
        }
    }

    [Test]
    [Arguments("GitHubReleases")]
    [Arguments("GitHub")]
    [Arguments("NuGet")]
    [Arguments("")]
    [Arguments(null)]
    public async Task FromWord_AWordOutsideTheSet_IsNull(string? word)
    {
        await Assert.That(ScanSourceType.FromWord(word)).IsNull()
            .Because("the old spellings are refused, not read as their kebab-case twins");
    }
}
