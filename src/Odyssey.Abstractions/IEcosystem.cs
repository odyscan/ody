namespace Odyssey.Abstractions;

/// <summary>
/// The facts about one ecosystem that code outside its engine needs. Each engine registers its own with
/// <c>AddEcosystem</c>, and <see cref="Ecosystems"/> answers from them.
/// </summary>
public interface IEcosystem : IEcosystemKeyed
{
    /// <summary>
    /// The name OSV indexes the ecosystem under, such as <c>NuGet</c>, or null when OSV does not index it: no
    /// package of it is then sent to OSV.
    /// </summary>
    string? OsvName { get; }

    /// <summary>The domains whose subdomains serve the ecosystem's public registry.</summary>
    IReadOnlyList<string> PublicRegistryDomains { get; }

    /// <summary>The public registry's URL, used for a package when nothing names its feed.</summary>
    string DefaultRegistryUrl { get; }

    /// <summary>The name a registry source of this ecosystem is given, such as <c>NuGet Registry</c>.</summary>
    string RegistrySourceName { get; }

    /// <summary>The comparer that decides whether two spellings of a version are the same version.</summary>
    StringComparer VersionComparer { get; }

    /// <summary>The comparer that decides whether two spellings of an identifier name the same package.</summary>
    StringComparer IdentifierComparer { get; }
}
