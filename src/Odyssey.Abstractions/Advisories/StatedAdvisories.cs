namespace Odyssey.Abstractions.Advisories;

/// <summary>Which advisories a report states, as its verdict decides.</summary>
public enum StatedAdvisories
{
    None,

    /// <summary>What this run's lookup found.</summary>
    ThisRun,

    /// <summary>
    /// What the replaced report stated. The lookup could not run, which is no sign they were withdrawn.
    /// </summary>
    Carried,
}
