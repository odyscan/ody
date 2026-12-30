namespace Odyssey.OpenCli.Store;

/// <summary>
/// What a discover could not read: the ecosystems with a failed lock file, and the repository-relative failed
/// manifests. Neither is evidence that a stored package went away.
/// </summary>
internal sealed record UnreadSources(IReadOnlyList<string> LockEcosystems, IReadOnlyList<string> Manifests)
{
    public static UnreadSources None { get; } = new([], []);
}
