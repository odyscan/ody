namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// What one file gave. <c>EnvironmentContextValue</c> is set only for an environment-context file, such as
/// <c>.nvmrc</c>. <c>ParseFailed</c> means <c>Integrations</c> says nothing: a failed lock file keeps the last good
/// transitive packages, and any other failed file stops its ecosystem's integrations being pruned. <c>Properties</c>
/// are what the file sets that a name, version or metadata may use, in file order.
/// </summary>
public sealed record DiscoveryResult(
    IReadOnlyList<DiscoveredIntegration> Integrations,
    bool IsSupported,
    string? EnvironmentContextValue = null,
    bool ParseFailed = false,
    IReadOnlyList<DeclaredProperty>? Properties = null
)
{
    internal static DiscoveryResult Unsupported { get; } = new([], IsSupported: false);

    public static DiscoveryResult Empty { get; } = new([], IsSupported: true);

    public static DiscoveryResult Unparsed { get; } = Empty with { ParseFailed = true };

    /// <summary>An environment-context file's <paramref name="value"/>, with no integrations.</summary>
    public static DiscoveryResult ForEnvironmentContext(string value) =>
        new([], IsSupported: true, EnvironmentContextValue: value);
}
