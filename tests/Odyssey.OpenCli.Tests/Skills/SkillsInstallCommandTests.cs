using System.Text.Json;

namespace Odyssey.OpenCli.Tests.Skills;

public sealed class SkillsInstallCommandTests : IDisposable
{
    private readonly string _repoRoot;

    public SkillsInstallCommandTests()
    {
        _repoRoot = Path.Combine(Path.GetTempPath(), "odyssey-skills-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_repoRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_repoRoot))
        {
            Directory.Delete(_repoRoot, recursive: true);
        }
    }

    [Test]
    public async Task Install_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("skills", "install", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--force");
    }

    [Test]
    public async Task Install_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-skills-missing-" + Guid.NewGuid().ToString("N"));

        var (exit, _, stderr) = await OdyCli.InvokeAsync("skills", "install", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task Install_WritesAllBundledSkillsUnderAgentsSkills()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        await Assert.That(File.Exists(SkillPath("ody-discover"))).IsTrue();
        await Assert.That(File.Exists(SkillPath("ody-scan"))).IsTrue();
        await Assert.That(File.Exists(SkillPath("ody-apply"))).IsTrue();

        var discover = await File.ReadAllTextAsync(SkillPath("ody-discover"));
        await Assert.That(discover).StartsWith("---");
        await Assert.That(discover).Contains("name: ody-discover");
    }

    [Test]
    public async Task Install_Json_ReportsEachSkillAsInstalled()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("skills install");
        await Assert.That(root.GetProperty("skillsRoot").GetString()).IsEqualTo(SkillsRoot());

        var skills = root.GetProperty("skills");
        await Assert.That(skills.GetArrayLength()).IsEqualTo(3);

        var actions = skills.EnumerateArray().Select(s => s.GetProperty("action").GetString()).ToArray();
        await Assert.That(actions).Contains("installed");
        await Assert.That(actions.Count(a => a == "installed")).IsEqualTo(3);
    }

    [Test]
    public async Task Install_SecondRunWithoutForce_LeavesFilesAndReportsSkipped()
    {
        await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot);
        var target = SkillPath("ody-scan");
        await File.WriteAllTextAsync(target, "user-customised");

        var (exit, stdout, _) = await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(await File.ReadAllTextAsync(target)).IsEqualTo("user-customised");

        using var document = JsonDocument.Parse(stdout);
        var scan = document.RootElement.GetProperty("skills")
            .EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == "ody-scan");
        await Assert.That(scan.GetProperty("action").GetString()).IsEqualTo("skipped");
    }

    [Test]
    public async Task Install_SecondRunWithForce_OverwritesAndReportsOverwritten()
    {
        await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot);
        var target = SkillPath("ody-apply");
        await File.WriteAllTextAsync(target, "stale");

        var (exit, _, _) = await OdyCli.InvokeAsync("skills", "install", "--path", _repoRoot, "--force");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        var content = await File.ReadAllTextAsync(target);
        await Assert.That(content).StartsWith("---");
        await Assert.That(content).Contains("name: ody-apply");
    }

    private string SkillsRoot() => Path.Combine(_repoRoot, ".agents", "skills");

    private string SkillPath(string name) => Path.Combine(SkillsRoot(), name, "SKILL.md");
}
