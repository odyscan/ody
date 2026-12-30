using Odyssey.Abstractions;

namespace Odyssey.Npm;

public sealed class NpmEcosystem : IEcosystem
{
    /// <summary>The ecosystem key, shared by discovery and scanning so their casing cannot drift.</summary>
    public const string Key = "npm";

    /// <summary>The public npm registry, where a package goes when no <c>.npmrc</c> routes it elsewhere.</summary>
    public const string DefaultRegistryUrl = "https://registry.npmjs.org";

    /// <summary>Whether <paramref name="registryUrl"/> is <see cref="DefaultRegistryUrl"/>, with or without a trailing slash.</summary>
    public static bool IsPublicRegistry(string registryUrl) =>
        registryUrl.TrimEnd('/').Equals(DefaultRegistryUrl, StringComparison.OrdinalIgnoreCase);

    string IEcosystemKeyed.Ecosystem => Key;

    public string OsvName => "npm";

    /// <summary><c>registry.yarnpkg.com</c> serves npm's own registry.</summary>
    public IReadOnlyList<string> PublicRegistryDomains { get; } = ["npmjs.org", "yarnpkg.com"];

    string IEcosystem.DefaultRegistryUrl => DefaultRegistryUrl;

    public string RegistrySourceName => "npm Registry";

    /// <summary>Prerelease tags are case-sensitive: <c>1.0.0-Beta</c> and <c>1.0.0-beta</c> are two versions.</summary>
    public StringComparer VersionComparer => StringComparer.Ordinal;

    /// <summary>Some old packages have capital letters: <c>JSONStream</c> and <c>jsonstream</c> are two packages.</summary>
    public StringComparer IdentifierComparer => StringComparer.Ordinal;
}
