namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class ChangelogFileNamesTests
{
    [Test]
    [Arguments("CHANGELOG.md", "CHANGELOG.md|Changelog.md|changelog.md")]
    [Arguments("Changelog.txt", "CHANGELOG.txt|Changelog.txt|changelog.txt")]
    [Arguments("ReleaseNotes.md", "RELEASENOTES.md|ReleaseNotes.md|Releasenotes.md|releasenotes.md")]
    [Arguments("HISTORY", "HISTORY|History|history")]
    public async Task Spellings_OfName_AreUpperListedTitleLowerWithExtensionCaseKept(string name, string expected)
    {
        var spellings = ChangelogFileNames.Spellings.Single(group => group.Contains(name));

        await Assert.That(string.Join("|", spellings)).IsEqualTo(expected);
    }

    [Test]
    public async Task All_TriesEveryNamesSpellingsBeforeTheNextName()
    {
        await Assert.That(string.Join("|", ChangelogFileNames.All.Take(4)))
            .IsEqualTo("CHANGELOG.md|Changelog.md|changelog.md|CHANGELOG");
    }

    [Test]
    public async Task All_HasNoRepeatedSpelling()
    {
        await Assert.That(ChangelogFileNames.All.Distinct(StringComparer.Ordinal).Count())
            .IsEqualTo(ChangelogFileNames.All.Count);
    }
}
