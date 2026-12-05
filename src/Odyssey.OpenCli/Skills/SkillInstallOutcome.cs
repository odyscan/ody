namespace Odyssey.OpenCli.Skills;

internal sealed record SkillInstallOutcome(string SkillName, string TargetPath, SkillInstallAction Action);
