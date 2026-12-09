namespace Odyssey.Reporting.Changelogs;

/// <summary>The changelog lines sorted into report categories.</summary>
/// <param name="BreakingChanges">Lines describing changes that break the consumer.</param>
/// <param name="Deprecations">Lines describing deprecated APIs.</param>
/// <param name="NewFeatures">Lines describing new features.</param>
/// <param name="MigrationSteps">Lines describing work the consumer has to do.</param>
/// <param name="Signals">How the lines were classified, for telemetry.</param>
internal sealed record ChangelogClassification(
    string[] BreakingChanges,
    string[] Deprecations,
    string[] NewFeatures,
    string[] MigrationSteps,
    ChangelogSignalCounts Signals)
{
    public static ChangelogClassification Empty { get; } = new([], [], [], [], default);

    /// <summary>The entries of all, in order and without repeats, and the sum of their signals.</summary>
    public static ChangelogClassification Combine(IReadOnlyList<ChangelogClassification> classifications) => new(
        [.. classifications.SelectMany(c => c.BreakingChanges).Distinct()],
        [.. classifications.SelectMany(c => c.Deprecations).Distinct()],
        [.. classifications.SelectMany(c => c.NewFeatures).Distinct()],
        [.. classifications.SelectMany(c => c.MigrationSteps).Distinct()],
        classifications.Aggregate(default(ChangelogSignalCounts), (sum, c) => sum + c.Signals));
}
