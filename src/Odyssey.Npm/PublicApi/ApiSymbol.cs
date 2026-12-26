namespace Odyssey.Npm.PublicApi;

/// <summary>Something a package's users can name, found by following imports and exports to where it is declared.</summary>
/// <param name="name">The name it is declared under.</param>
/// <param name="scope">Where it is declared, or null when that is outside the package.</param>
/// <param name="declarations">Its declarations; none for a whole module.</param>
internal sealed class ApiSymbol(string name, ApiScope? scope, IReadOnlyList<ApiDeclaration> declarations)
{
    public string Name { get; } = name;

    public ApiScope? Scope { get; } = scope;

    public IReadOnlyList<ApiDeclaration> Declarations { get; } = declarations;

    /// <summary>The names inside it, for a namespace or a module.</summary>
    public ApiScope? Content { get; } = declarations.Count == 0 ? scope : declarations.FirstOrDefault(declaration => declaration.Content is not null)?.Content;

    /// <summary>Whether its declaration can't be read: it is another package's, or a name nobody declares.</summary>
    public bool IsUnknown => Scope is null;

    public string File => Declarations.Count > 0 ? Declarations[0].File : Scope?.File ?? string.Empty;

    public bool IsInternal { get; } = declarations.Any(declaration => declaration.Tags.IsInternal);

    /// <summary>The message when every declaration of it is deprecated, else null.</summary>
    public string? Deprecated { get; } =
        declarations.Count > 0 && declarations.All(declaration => declaration.Tags.Deprecated is not null) ? declarations[0].Tags.Deprecated : null;
}
