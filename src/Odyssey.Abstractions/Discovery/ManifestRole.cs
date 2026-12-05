namespace Odyssey.Abstractions.Discovery;

/// <summary>The role a file plays in discovery: whether its integrations are tracked or only supply versions.</summary>
public enum ManifestRole
{
    /// <summary>
    /// A file a person writes, such as <c>.csproj</c> or <c>package.json</c>. Each dependency is tracked.
    /// </summary>
    DeclarationManifest = 0,

    /// <summary>
    /// A lock file a tool writes, such as <c>package-lock.json</c>. It supplies resolved versions but is
    /// never tracked itself, so its transitive entries stay untracked.
    /// </summary>
    ResolutionSnapshot = 1,

    /// <summary>
    /// A file such as <c>.nvmrc</c> that gives one value to the occurrences below its directory. It yields
    /// no integration.
    /// </summary>
    EnvironmentContext = 2,
}
