namespace Odyssey.Npm.PublicApi;

/// <summary>What the text of a type says about its members.</summary>
internal sealed class TypeShape
{
    /// <summary>The members it has.</summary>
    public Dictionary<string, ApiMember> Members { get; } = new(StringComparer.Ordinal);

    /// <summary>Members it may have, such as those only one side of a union has.</summary>
    public HashSet<string> Possible { get; } = new(StringComparer.Ordinal);

    /// <summary>The types whose members it also has, or may have when not certain.</summary>
    public List<(ApiLink Link, bool IsCertain)> Bases { get; } = [];

    /// <summary>Whether it may have members this reader can't name, as with <c>[key: string]</c>.</summary>
    public bool IsOpaque { get; set; }

    public void Add(string name, ApiMember member) =>
        Members[name] = Members.TryGetValue(name, out var overload) ? overload.With(member) : member;

    /// <summary>Adds what <paramref name="part"/> has. When not certain, it only may have it.</summary>
    public void Add(TypeShape part, bool isCertain)
    {
        IsOpaque |= part.IsOpaque;
        Possible.UnionWith(part.Possible);
        Bases.AddRange(part.Bases.Select(type => (type.Link, type.IsCertain && isCertain)));
        if (!isCertain)
        {
            Possible.UnionWith(part.Members.Keys);
            return;
        }

        foreach (var (name, member) in part.Members)
            Add(name, member);
    }
}
