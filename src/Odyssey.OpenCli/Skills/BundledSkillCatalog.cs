using System.Reflection;

namespace Odyssey.OpenCli.Skills;

/// <summary>Loads the skills embedded in the <c>ody</c> assembly from <c>Skills/*.md</c>.</summary>
internal static class BundledSkillCatalog
{
    private static readonly (string Name, string ResourceName)[] Entries =
    [
        ("ody-discover", "Odyssey.OpenCli.Skills.Discover.md"),
        ("ody-scan", "Odyssey.OpenCli.Skills.Scan.md"),
        ("ody-apply", "Odyssey.OpenCli.Skills.Apply.md"),
    ];

    public static IReadOnlyList<BundledSkill> Load() => Load(typeof(BundledSkillCatalog).Assembly);

    /// <summary>Loads every bundled skill from <paramref name="assembly"/>; a missing resource throws.</summary>
    internal static IReadOnlyList<BundledSkill> Load(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var skills = new List<BundledSkill>(Entries.Length);
        foreach (var (name, resourceName) in Entries)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                throw new InvalidOperationException(
                    $"Bundled skill resource '{resourceName}' is missing from assembly " +
                    $"'{assembly.GetName().Name}'. Check that 'Skills/{name.Replace("ody-", "", StringComparison.Ordinal)}.md' " +
                    $"is an <EmbeddedResource>.");
            }
            using var reader = new StreamReader(stream);
            skills.Add(new BundledSkill(name, reader.ReadToEnd()));
        }
        return skills;
    }
}
