using System.Reflection.Metadata;

namespace Odyssey.NuGet.PublicApi;

/// <summary>Reads type names from an assembly's metadata, which may be hostile: a chain of nested types may loop.</summary>
internal sealed class MetadataNames(MetadataReader metadata, ReadBudget budget)
{
    /// <summary>The name of a base type that metadata gives in a form this reader does not follow.</summary>
    private const string Unreadable = "?";

    private const int MaxNesting = 16;

    /// <summary>The two bytes that open a generic type in a signature, before the type itself.</summary>
    private const byte GenericInstance = 0x15;

    public string Text(StringHandle handle)
    {
        budget.SpendText(metadata.GetBlobReader(handle).Length);
        return metadata.GetString(handle);
    }

    /// <summary>The type and the types it is nested in, outermost first.</summary>
    public IReadOnlyList<TypeDefinition> Nesting(TypeDefinitionHandle handle)
    {
        List<TypeDefinition> chain = [];
        while (!handle.IsNil)
        {
            if (chain.Count == MaxNesting)
                throw new BadImageFormatException("The assembly nests types too deep.");

            var type = metadata.GetTypeDefinition(handle);
            chain.Insert(0, type);
            handle = type.GetDeclaringType();
        }

        return chain;
    }

    public string NameOf(IReadOnlyList<TypeDefinition> nesting) =>
        InNamespace(nesting[0].Namespace, string.Join('+', nesting.Select(type => Text(type.Name))));

    /// <summary>The name as C# writes it. A nested type's parameters start with those of the types around it.</summary>
    public string DisplayNameOf(IReadOnlyList<TypeDefinition> nesting)
    {
        string[] parameters = [.. nesting[^1].GetGenericParameters().Select(p => Text(metadata.GetGenericParameter(p).Name))];
        List<string> parts = [];
        var used = 0;
        foreach (var name in nesting.Select(type => Text(type.Name)))
        {
            var tick = name.IndexOf('`');
            if (tick < 0 || !int.TryParse(name.AsSpan(tick + 1), out var arity) || arity < 1 || arity > parameters.Length - used)
            {
                parts.Add(name);
                continue;
            }

            parts.Add($"{name[..tick]}<{string.Join(", ", parameters.Skip(used).Take(arity))}>");
            used += arity;
        }

        return InNamespace(nesting[0].Namespace, string.Join('.', parts));
    }

    /// <summary>The metadata name of a type that another one names, without its generic arguments.</summary>
    public string NameOf(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => NameOf(Nesting((TypeDefinitionHandle)handle)),
        HandleKind.TypeReference => NameOf((TypeReferenceHandle)handle),
        HandleKind.TypeSpecification => NameOf((TypeSpecificationHandle)handle),
        _ => Unreadable,
    };

    private string NameOf(TypeSpecificationHandle handle)
    {
        var signature = metadata.GetBlobReader(metadata.GetTypeSpecification(handle).Signature);
        if (signature.ReadByte() != GenericInstance)
            return Unreadable;

        signature.ReadByte();
        var generic = signature.ReadTypeHandle();
        return generic.Kind == HandleKind.TypeSpecification ? Unreadable : NameOf(generic);
    }

    private string NameOf(TypeReferenceHandle handle)
    {
        var type = metadata.GetTypeReference(handle);
        var name = Text(type.Name);
        for (var depth = 0; type.ResolutionScope.Kind == HandleKind.TypeReference; depth++)
        {
            if (depth == MaxNesting)
                throw new BadImageFormatException("The assembly nests types too deep.");

            type = metadata.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);
            name = $"{Text(type.Name)}+{name}";
        }

        return InNamespace(type.Namespace, name);
    }

    public string InNamespace(StringHandle space, string name) => space.IsNil ? name : $"{Text(space)}.{name}";
}
