namespace Odyssey.Orchestration.Scanning.Probers;

public sealed class EnrichmentProberOptions
{
    /// <summary>Wall-clock budget for all probes together.</summary>
    internal int TotalTimeoutMs { get; set; } = 5_000;

    /// <summary>Timeout for one probe request; just under the total, so one slow host cannot use it all.</summary>
    public int PerProbeTimeoutMs { get; set; } = 4_000;

    /// <summary>
    /// Most GitHub repositories probed per hint. Candidates come from untrusted metadata; the least
    /// authoritative beyond the cap are dropped and logged.
    /// </summary>
    internal int MaxGitHubRepos { get; set; } = 10;

    /// <summary>Most other pages probed per hint, capped the same way as <see cref="MaxGitHubRepos"/>.</summary>
    internal int MaxPageProbes { get; set; } = 10;
}
