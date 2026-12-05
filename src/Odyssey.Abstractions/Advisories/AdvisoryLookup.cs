namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// The result of an advisory lookup. When <see cref="Checked"/> is <c>false</c> the version was not
/// checked, and callers must say so rather than report it clean.
/// </summary>
public readonly record struct AdvisoryLookup(bool Checked, IReadOnlyList<SecurityAdvisory> Advisories)
{
    /// <summary>
    /// Whether the lookup completed. Always true when advisories are present, since a found advisory proves
    /// the lookup ran. Fixed up rather than thrown, so a provider bug does not fail a scan.
    /// </summary>
    public bool Checked { get; } = Checked || Advisories is { Count: > 0 };

    /// <summary>
    /// The advisories found. Empty when none were found, the lookup failed, or the value is <c>default</c>.
    /// </summary>
    public IReadOnlyList<SecurityAdvisory> Advisories { get => field ?? []; } = Advisories;

    public static AdvisoryLookup Clean { get; } = new(true, []);

    public static AdvisoryLookup Unavailable { get; } = new(false, []);

    public static AdvisoryLookup Found(IReadOnlyList<SecurityAdvisory> advisories) => new(true, advisories);
}
