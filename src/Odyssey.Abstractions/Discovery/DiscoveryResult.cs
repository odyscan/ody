namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// The result of one project-file discovery pass, before consolidation across manifests.
/// <c>EnvironmentContextValue</c> is set only for an environment-context file, such as the Node version in
/// <c>.nvmrc</c>. <c>ParseFailed</c> means <c>Integrations</c> says nothing: a failed lock file keeps the last good
/// transitive packages, and a failed manifest stops its ecosystem's integrations being pruned.
/// </summary>
public sealed record DiscoveryResult(
    IReadOnlyList<DiscoveredIntegration> Integrations,
    bool IsSupported,
    string? EnvironmentContextValue = null,
    bool ParseFailed = false
)
{
    internal static DiscoveryResult Unsupported { get; } = new([], IsSupported: false);

    public static DiscoveryResult Empty { get; } = new([], IsSupported: true);

    public static DiscoveryResult Unparsed { get; } = Empty with { ParseFailed = true };

    /// <summary>An environment-context file's <paramref name="value"/>, with no integrations.</summary>
    public static DiscoveryResult ForEnvironmentContext(string value) =>
        new([], IsSupported: true, EnvironmentContextValue: value);
}
