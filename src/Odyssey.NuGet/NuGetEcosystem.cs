using NuGet.Versioning;
using Odyssey.Abstractions;

namespace Odyssey.NuGet;

public sealed class NuGetEcosystem : IEcosystem
{
    /// <summary>The key both discovery and scanning register under, so the two never drift apart.</summary>
    public const string Key = "nuget";

    /// <summary>The public NuGet v3 service index. Packages without a <c>nuget.config</c> feed resolve here.</summary>
    public const string DefaultRegistryUrl = "https://api.nuget.org/v3/index.json";

    string IEcosystemKeyed.Ecosystem => Key;

    public string OsvName => "NuGet";

    public IReadOnlyList<string> PublicRegistryDomains { get; } = ["nuget.org"];

    string IEcosystem.DefaultRegistryUrl => DefaultRegistryUrl;

    public string RegistrySourceName => "NuGet Registry";

    public StringComparer VersionComparer => StringComparer.OrdinalIgnoreCase;

    StringComparer IEcosystem.IdentifierComparer => IdentifierComparer;

    internal static StringComparer IdentifierComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// The spelling the registry stores a version under (<c>4.0</c> → <c>4.0.0</c>, <c>1.0.0.0</c> →
    /// <c>1.0.0</c>). A string that is not a version comes back as written. Case is kept: NuGet and every
    /// version match ignore it.
    /// </summary>
    public static string CanonicalVersion(string version) =>
        NuGetVersion.TryParse(version.Trim(), out var parsed) ? parsed.ToNormalizedString() : version;
}
