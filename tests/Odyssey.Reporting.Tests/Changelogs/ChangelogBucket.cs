using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

internal static class ChangelogBucket
{
    /// <summary>
    /// Throws on an unknown name, so a typo in a test row fails instead of checking the wrong bucket.
    /// </summary>
    public static string[] Of(ChangelogClassification result, string name) => name switch
    {
        "NewFeatures" => result.NewFeatures,
        "Deprecations" => result.Deprecations,
        "BreakingChanges" => result.BreakingChanges,
        "MigrationSteps" => result.MigrationSteps,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a category.")
    };
}
