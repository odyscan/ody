using System.Text.RegularExpressions;
using System.Xml.Linq;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Fills in versions kept in MSBuild properties, such as <c>$(AspNetVersion)</c>.</summary>
/// <remarks>
/// Imports are not followed. A central version uses what <c>Directory.Packages.props</c> sees, not what one project
/// below it overrides.
/// </remarks>
internal static partial class MsBuildProperties
{
    private const int MaxValueLength = 256;
    private static readonly string[] InheritedFilesStrongestLast =
        ["Directory.Build.props", "Directory.Packages.props"];

    /// <summary>The properties a project sets, in file order; one that depends on a condition has no value.</summary>
    internal static IReadOnlyList<DeclaredProperty> Read(XDocument project) =>
        [.. (project.Root?.Elements() ?? []).SelectMany(element => element.Name.LocalName switch
        {
            "PropertyGroup" => element.Elements().Select(property => ReadProperty(element, property)),
            "Choose" => element.Descendants()
                .Where(e => e.Parent?.Name.LocalName == "PropertyGroup")
                .Select(property => new DeclaredProperty(property.Name.LocalName, null)),
            _ => [],
        })];

    private static DeclaredProperty ReadProperty(XElement group, XElement property)
    {
        var isPlainValue = !property.HasElements
            && group.Attribute("Condition") is null
            && property.Attribute("Condition") is null;
        return new DeclaredProperty(property.Name.LocalName, isPlainValue ? property.Value.Trim() : null);
    }

    internal static bool HasReference(string? text) => text?.Contains("$(", StringComparison.Ordinal) == true;

    /// <summary>
    /// Fills in each version that names a property, with the values the nearest <c>Directory.Build.props</c>, the
    /// nearest <c>Directory.Packages.props</c> and its own file set, in that order. Unknown versions become null.
    /// </summary>
    internal static IReadOnlyList<DiscoveredIntegration> ResolveVersions(
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyDictionary<string, IReadOnlyList<DeclaredProperty>?> propertiesByFile)
    {
        if (!declarations.Any(d => HasReference(d.Constraint)))
            return declarations;

        var inherited = InheritedFilesStrongestLast
            .Select(name => FilesByDirectory(propertiesByFile.Keys, name))
            .ToList();
        return declarations.GroupBy(d => d.SourceFilePath).SelectMany(ResolveFile).ToList();

        IEnumerable<DiscoveredIntegration> ResolveFile(IGrouping<string, DiscoveredIntegration> file)
        {
            if (!file.Any(d => HasReference(d.Constraint)))
                return file;

            var values = Evaluate(inherited
                .Select(files => NearestAncestorContextResolver.Resolve(files, file.Key))
                .Append(file.Key)
                .OfType<string>()
                .Distinct()
                .Select(propertiesByFile.GetValueOrDefault));
            return file.Select(d => HasReference(d.Constraint) ? ResolveVersion(d, values) : d);
        }
    }

    private static DiscoveredIntegration ResolveVersion(
        DiscoveredIntegration declaration, IReadOnlyDictionary<string, string?> values)
    {
        var rawVersion = Expand(declaration.Constraint!, values);
        var (version, constraint, isFrozen) = VersionRangeResolver.Resolve(rawVersion);
        return declaration with { Version = version, Constraint = constraint, IsFrozen = isFrozen };
    }

    private static IReadOnlyDictionary<string, string> FilesByDirectory(IEnumerable<string> files, string fileName) =>
        NearestAncestorContextResolver.BuildDirectoryMap(files
            .Where(file => string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
            .Select(file => new EnvironmentContextFile(file, file)));

    /// <summary>
    /// Each property's final value. As in MSBuild, a value sees only what was set before it. A null file could not be
    /// read and may have replaced anything, so it clears what came before.
    /// </summary>
    private static Dictionary<string, string?> Evaluate(IEnumerable<IReadOnlyList<DeclaredProperty>?> files)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (file is null)
                values.Clear();

            foreach (var (name, rawValue) in file ?? [])
                values[name] = rawValue is null ? null : Expand(rawValue, values);
        }

        return values;
    }

    /// <summary>The text with its properties filled in; null when one is unknown or the text is too long.</summary>
    private static string? Expand(string text, IReadOnlyDictionary<string, string?> values)
    {
        if (text.Length > MaxValueLength)
            return null;

        var allKnown = true;
        var expanded = PropertyReference().Replace(text, reference =>
        {
            var value = values.GetValueOrDefault(reference.Groups["name"].Value);
            allKnown &= value is not null;
            return value ?? string.Empty;
        });

        return allKnown && expanded.Length <= MaxValueLength && !HasReference(expanded) ? expanded : null;
    }

    [GeneratedRegex(@"\$\(\s*(?<name>[A-Za-z_][A-Za-z0-9_-]*)\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex PropertyReference();
}
