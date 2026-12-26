namespace Odyssey.Npm.PublicApi;

/// <summary>The names in a file, a namespace or a <c>declare module</c> block.</summary>
/// <param name="file">The file it was first seen in.</param>
/// <param name="parent">Where names it lacks are looked up, or null for a file.</param>
internal sealed class ApiScope(string file, ApiScope? parent)
{
    private readonly Dictionary<string, ApiScope> _namespaces = new(StringComparer.Ordinal);

    private readonly HashSet<string> _implicit = new(StringComparer.Ordinal);

    public string File { get; } = file;

    public ApiScope? Parent { get; } = parent;

    public Dictionary<string, List<ApiDeclaration>> Declarations { get; } = new(StringComparer.Ordinal);

    /// <summary>What it imports, by the name used here.</summary>
    public Dictionary<string, ApiLink> Imports { get; } = new(StringComparer.Ordinal);

    /// <summary>What its <c>export</c> lists name, by the name users import.</summary>
    public Dictionary<string, ApiLink> Exports { get; } = new(StringComparer.Ordinal);

    /// <summary>The declarations users can name.</summary>
    public HashSet<string> Exported { get; } = new(StringComparer.Ordinal);

    /// <summary>The modules it exports everything from.</summary>
    public List<string> Stars { get; } = [];

    /// <summary>What <c>export =</c> names, or null.</summary>
    public ApiLink? Assigned { get; set; }

    /// <summary>The block being read.</summary>
    public ExportBlock Block { get; private set; } = new();

    /// <summary>Whether a file can be imported. One without imports or exports only declares globals.</summary>
    public bool IsModule { get; set; } = parent is not null;

    public void Declare(string name, ApiDeclaration declaration)
    {
        Block.Names.Add(name);
        if (!Declarations.TryGetValue(name, out var all))
            Declarations[name] = all = [];
        all.Add(declaration);
    }

    /// <summary>Whether a name is exported only because nothing says what is.</summary>
    public bool IsImplicit(string name) => _implicit.Contains(name);

    /// <summary>Starts a block and returns the one it is written in, which <see cref="EndBlock"/> goes back to.</summary>
    public ExportBlock StartBlock()
    {
        var outer = Block;
        Block = new ExportBlock();
        return outer;
    }

    public void EndBlock(ExportBlock outer)
    {
        if (!Block.ListsExports)
        {
            _implicit.UnionWith(Block.Names.Where(name => !Exported.Contains(name)));
            Exported.UnionWith(Block.Names);
        }

        Block = outer;
    }

    /// <summary>The namespace of that name, the same one for each block that adds to it.</summary>
    public ApiScope Namespace(string name, string file)
    {
        if (!_namespaces.TryGetValue(name, out var known))
            _namespaces[name] = known = new ApiScope(file, this);
        return known;
    }
}
