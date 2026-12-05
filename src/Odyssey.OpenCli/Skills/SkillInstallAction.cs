namespace Odyssey.OpenCli.Skills;

/// <summary>What <see cref="SkillsInstaller"/> did to one bundled skill.</summary>
internal enum SkillInstallAction
{
    Installed,

    /// <summary>An existing SKILL.md was replaced because <c>--force</c> was given.</summary>
    Overwritten,

    /// <summary>An existing SKILL.md was left as it was.</summary>
    Skipped,
}
