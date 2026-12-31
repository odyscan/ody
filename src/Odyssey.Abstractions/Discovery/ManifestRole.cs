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
    /// A file that yields no integration but says something about those below its directory: one value, as
    /// <c>.nvmrc</c> does, or properties, as <c>Directory.Build.props</c> does.
    /// </summary>
    EnvironmentContext = 2,
}
