using Odyssey.OpenCli.Skills;

namespace Odyssey.OpenCli.Tests.Skills;

public sealed class SkillsInstallerTests : IDisposable
{
    private readonly string _root;

    public SkillsInstallerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "odyssey-skills-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task Install_WritesEachSkillAsSkilMdInItsOwnFolder()
    {
        var skills = new[]
        {
            new BundledSkill("ody-discover", "# discover skill body"),
            new BundledSkill("ody-scan", "# scan skill body"),
        };

        var outcomes = SkillsInstaller.Install(_root, skills, force: false);

        await Assert.That(outcomes).Count().IsEqualTo(2);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "ody-discover", "SKILL.md"))).IsEqualTo("# discover skill body");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(_root, "ody-scan", "SKILL.md"))).IsEqualTo("# scan skill body");
    }

    [Test]
    public async Task Install_NewSkill_ReportsInstalled()
    {
        var outcomes = SkillsInstaller.Install(_root, [new BundledSkill("ody-apply", "body")], force: false);

        await Assert.That(outcomes[0].Action).IsEqualTo(SkillInstallAction.Installed);
        await Assert.That(outcomes[0].SkillName).IsEqualTo("ody-apply");
        await Assert.That(outcomes[0].TargetPath).IsEqualTo(Path.Combine(_root, "ody-apply", "SKILL.md"));
    }

    [Test]
    public async Task Install_ExistingSkillWithoutForce_ReportsSkippedAndLeavesFileUntouched()
    {
        var targetDir = Path.Combine(_root, "ody-scan");
        Directory.CreateDirectory(targetDir);
        await File.WriteAllTextAsync(Path.Combine(targetDir, "SKILL.md"), "user-edited content");

        var outcomes = SkillsInstaller.Install(_root, [new BundledSkill("ody-scan", "new body")], force: false);

        await Assert.That(outcomes[0].Action).IsEqualTo(SkillInstallAction.Skipped);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(targetDir, "SKILL.md"))).IsEqualTo("user-edited content");
    }

    [Test]
    public async Task Install_ExistingSkillWithForce_ReportsOverwrittenAndReplacesFile()
    {
        var targetDir = Path.Combine(_root, "ody-scan");
        Directory.CreateDirectory(targetDir);
        await File.WriteAllTextAsync(Path.Combine(targetDir, "SKILL.md"), "old");

        var outcomes = SkillsInstaller.Install(_root, [new BundledSkill("ody-scan", "fresh")], force: true);

        await Assert.That(outcomes[0].Action).IsEqualTo(SkillInstallAction.Overwritten);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(targetDir, "SKILL.md"))).IsEqualTo("fresh");
    }

    [Test]
    public async Task Install_CreatesMissingSkillsDirectoryTree()
    {
        var nestedRoot = Path.Combine(_root, "deep", "nest", ".agents", "skills");

        SkillsInstaller.Install(nestedRoot, [new BundledSkill("ody-discover", "body")], force: false);

        await Assert.That(File.Exists(Path.Combine(nestedRoot, "ody-discover", "SKILL.md"))).IsTrue();
    }

    [Test]
    public async Task Install_EmptySkillList_LeavesDirectoryUntouchedAndReturnsEmpty()
    {
        var outcomes = SkillsInstaller.Install(_root, Array.Empty<BundledSkill>(), force: false);

        await Assert.That(outcomes).Count().IsEqualTo(0);
        await Assert.That(Directory.GetDirectories(_root)).Count().IsEqualTo(0);
    }
}
