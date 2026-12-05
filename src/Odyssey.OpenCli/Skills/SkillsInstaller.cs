namespace Odyssey.OpenCli.Skills;

/// <summary>Writes bundled skills into a repository's skills directory.</summary>
internal static class SkillsInstaller
{
    public const string SkillFileName = "SKILL.md";

    /// <summary>
    /// Writes each skill to <c><paramref name="skillsRoot"/>/&lt;name&gt;/SKILL.md</c>, creating folders as
    /// needed. An existing file is kept unless <paramref name="force"/> is set, so a user's edits survive a
    /// re-install.
    /// </summary>
    /// <returns>One <see cref="SkillInstallOutcome"/> per skill, in input order.</returns>
    public static IReadOnlyList<SkillInstallOutcome> Install(
        string skillsRoot,
        IReadOnlyList<BundledSkill> skills,
        bool force)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillsRoot);
        ArgumentNullException.ThrowIfNull(skills);

        var outcomes = new List<SkillInstallOutcome>(skills.Count);
        foreach (var skill in skills)
        {
            outcomes.Add(InstallOne(skillsRoot, skill, force));
        }
        return outcomes;
    }

    private static SkillInstallOutcome InstallOne(string skillsRoot, BundledSkill skill, bool force)
    {
        var targetDirectory = Path.Combine(skillsRoot, skill.Name);
        Directory.CreateDirectory(targetDirectory);

        var targetPath = Path.Combine(targetDirectory, SkillFileName);
        var exists = File.Exists(targetPath);
        if (exists && !force)
        {
            return new SkillInstallOutcome(skill.Name, targetPath, SkillInstallAction.Skipped);
        }

        File.WriteAllText(targetPath, skill.Content);
        return new SkillInstallOutcome(
            skill.Name,
            targetPath,
            exists ? SkillInstallAction.Overwritten : SkillInstallAction.Installed);
    }
}
