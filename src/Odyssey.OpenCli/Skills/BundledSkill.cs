namespace Odyssey.OpenCli.Skills;

/// <summary>An agent skill bundled with the <c>ody</c> CLI.</summary>
/// <param name="Name">The skill folder name (e.g. <c>ody-discover</c>), unique within the skills directory.</param>
/// <param name="Content">The full <c>SKILL.md</c> body, frontmatter included.</param>
internal sealed record BundledSkill(string Name, string Content);
