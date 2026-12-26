namespace Odyssey.Npm.PublicApi;

/// <summary>One statement that declares a name. TypeScript lets several declare the same one.</summary>
/// <param name="Tags">What its doc comment says.</param>
/// <param name="File">The path in the package of the file that has it.</param>
internal sealed record ApiDeclaration(DocTags Tags, string File)
{
    /// <summary>The members of its instances, or null when it is not a type.</summary>
    public TypeShape? Instance { get; init; }

    /// <summary>The members of the value itself, such as a class's static ones, or null when it is only a type.</summary>
    public TypeShape? Value { get; init; }

    /// <summary>What a namespace holds.</summary>
    public ApiScope? Content { get; init; }

    /// <summary>What <c>import a = b.c</c> stands for.</summary>
    public ApiLink? Alias { get; init; }
}
