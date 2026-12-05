using Odyssey.OpenCli.Skills;

namespace Odyssey.OpenCli.Tests.Skills;

public sealed class BundledSkillCatalogTests
{
    [Test]
    public async Task Load_ReturnsTheThreeBundledSkills()
    {
        var skills = BundledSkillCatalog.Load();

        var names = skills.Select(s => s.Name).ToArray();
        await Assert.That(names).Contains("ody-discover");
        await Assert.That(names).Contains("ody-scan");
        await Assert.That(names).Contains("ody-apply");
        await Assert.That(skills).Count().IsEqualTo(3);
    }

    [Test]
    public async Task Load_EachSkillHasFrontmatterNamingIt()
    {
        var skills = BundledSkillCatalog.Load();

        foreach (var skill in skills)
        {
            await Assert.That(skill.Content).StartsWith("---");
            await Assert.That(skill.Content).Contains($"name: {skill.Name}");
        }
    }

    [Test]
    public async Task Load_EachSkillHasNonEmptyBody()
    {
        var skills = BundledSkillCatalog.Load();

        foreach (var skill in skills)
        {
            await Assert.That(skill.Content.Length).IsGreaterThan(100);
        }
    }
}
