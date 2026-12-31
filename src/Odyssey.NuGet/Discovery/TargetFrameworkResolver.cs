using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Fills in the target frameworks a project keeps in a property or inherits from the props above it.</summary>
internal static class TargetFrameworkResolver
{
    private static readonly string[] FrameworkPropertiesStrongestFirst =
        [TargetFrameworkExtensions.SingleProperty, TargetFrameworkExtensions.MultipleProperty];

    /// <summary>
    /// Adds the frameworks to each SDK project declaration that has none. One that uses an unknown property stays
    /// without, since a guessed list would hide versions the project can use.
    /// </summary>
    internal static IReadOnlyList<DiscoveredIntegration> ResolveFrameworks(
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyDictionary<string, IReadOnlyList<DeclaredProperty>?> propertiesByFile)
    {
        var propertiesSeenBy = MsBuildProperties.PropertiesSeenBy(propertiesByFile);
        var frameworksByProject = declarations
            .Where(LacksFrameworks)
            .Select(d => d.SourceFilePath)
            .Distinct()
            .ToDictionary(path => path, path => FrameworksOf(propertiesSeenBy(path)));

        return
        [
            .. declarations.Select(d => LacksFrameworks(d) && frameworksByProject[d.SourceFilePath] is { Length: > 0 } tfms
                ? d with { Metadata = NuGetOccurrenceMetadata.WithTfms(d.Metadata, tfms) }
                : d),
        ];
    }

    internal static string[] SplitMonikerList(string monikers) =>
        monikers.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool LacksFrameworks(DiscoveredIntegration declaration) =>
        SdkProjectFileDiscoverer.ProjectExtensions.Contains(
            Path.GetExtension(declaration.SourceFilePath), StringComparer.OrdinalIgnoreCase)
        && !NuGetOccurrenceMetadata.HasTfms(declaration.Metadata);

    private static string[] FrameworksOf(IReadOnlyList<IReadOnlyList<DeclaredProperty>?> files)
    {
        var unconditioned = files.Select(WithoutConditionedFrameworks).ToList();
        var nearestSettings = unconditioned
            .AsEnumerable()
            .Reverse()
            .Select(file => FrameworkPropertiesStrongestFirst.Where(name => Sets(file, name)).ToList())
            .FirstOrDefault(names => names.Count > 0) ?? [];

        var values = MsBuildProperties.Evaluate(unconditioned);
        var monikers = nearestSettings
            .Select(name => values.GetValueOrDefault(name))
            .FirstOrDefault(value => value is not "");
        return SplitMonikerList(monikers ?? string.Empty);
    }

    private static IReadOnlyList<DeclaredProperty>? WithoutConditionedFrameworks(IReadOnlyList<DeclaredProperty>? file) =>
        file?.Where(p => p.RawValue is not null
            || !FrameworkPropertiesStrongestFirst.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToList();

    private static bool Sets(IReadOnlyList<DeclaredProperty>? file, string name) =>
        file?.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(p.RawValue)) == true;
}
