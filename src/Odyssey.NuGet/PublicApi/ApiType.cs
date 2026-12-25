namespace Odyssey.NuGet.PublicApi;

/// <summary>A public type of an assembly.</summary>
/// <param name="Name">Its metadata name, such as <c>Polly.Policy`1+Builder</c>.</param>
/// <param name="DisplayName">The name as C# writes it, such as <c>Polly.Policy&lt;TResult&gt;.Builder</c>.</param>
/// <param name="Bases">The metadata names of its base type, or of the interfaces an interface extends.</param>
/// <param name="Members">Its public and protected members by name.</param>
/// <param name="ObsoleteMessage">Null when the type is not obsolete; empty when no message is given.</param>
internal sealed record ApiType(
    string Name,
    string DisplayName,
    IReadOnlyList<string> Bases,
    IReadOnlyDictionary<string, ApiMember> Members,
    string? ObsoleteMessage)
{
    /// <summary>The name of a constructor in metadata, the one kind of member a type never inherits.</summary>
    public const string Constructor = ".ctor";

    /// <summary>The path in the package of the assembly that has the type.</summary>
    public required string File { get; init; }

    private static readonly string[] ValueTypeBase = ["System.ValueType"];

    /// <summary>
    /// Whether the name says it is not for users: a namespace part as in <c>Npgsql.Internal</c>, a type that starts with
    /// an underscore, or one only a compiler can name.
    /// </summary>
    public bool IsInternal { get; } = HasInternalName(Name);

    /// <summary>A struct can always be made without arguments, though it lists no constructor for that.</summary>
    public bool IsStruct => Bases.SequenceEqual(ValueTypeBase, StringComparer.Ordinal);

    /// <summary>The metadata name of the type this one is nested in, or null.</summary>
    public string? DeclaringType => Name.LastIndexOf('+') is var plus and > 0 ? Name[..plus] : null;

    private static bool HasInternalName(string name)
    {
        var nesting = name.Split('+');
        var outermost = nesting[0].Split('.');
        return name.Contains('<')
            || outermost.SkipLast(1).Contains("Internal", StringComparer.Ordinal)
            || nesting.Skip(1).Append(outermost[^1]).Any(type => type.StartsWith('_'));
    }
}
