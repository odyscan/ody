using System.Reflection.Metadata;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.PublicApi;

/// <summary>Reads the two attributes the comparison needs, without loading the assembly.</summary>
internal sealed class MetadataAttributes(MetadataReader metadata, MetadataNames names, ReadBudget budget)
{
    private const int MaxMessageLength = 300;

    private const ushort ValueStart = 1;

    /// <summary>
    /// How the message starts that the compiler itself puts on a type or constructor to keep older compilers away. Such a
    /// type is not obsolete.
    /// </summary>
    private static readonly string[] CompilerMessages =
        ["Types with embedded references are not supported", "Constructors of types with required members are not supported"];

    private readonly Dictionary<EntityHandle, string> _typeNames = [];

    public bool IsCompilerGenerated(CustomAttributeHandleCollection attributes) =>
        Find(attributes, "System.Runtime.CompilerServices.CompilerGeneratedAttribute") is not null;

    /// <summary>The message of an <c>[Obsolete]</c>, empty when it has none, or null when there is no such mark.</summary>
    public string? ObsoleteMessage(CustomAttributeHandleCollection attributes)
    {
        if (Find(attributes, "System.ObsoleteAttribute") is not { } obsolete)
            return null;

        var message = FirstArgument(obsolete);
        return CompilerMessages.Any(start => message.StartsWith(start, StringComparison.Ordinal))
            ? null
            : string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Truncated(MaxMessageLength);
    }

    /// <summary>The attribute whose type another assembly declares, as both of these always are.</summary>
    private CustomAttribute? Find(CustomAttributeHandleCollection attributes, string type)
    {
        foreach (var attribute in budget.Counted(attributes).Select(metadata.GetCustomAttribute))
        {
            if (attribute.Constructor.Kind == HandleKind.MemberReference
                && metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is { Kind: HandleKind.TypeReference } parent
                && TypeName(parent) == type)
            {
                return attribute;
            }
        }

        return null;
    }

    private string TypeName(EntityHandle type)
    {
        if (!_typeNames.TryGetValue(type, out var name))
            _typeNames[type] = name = names.NameOf(type);

        return name;
    }

    private string FirstArgument(CustomAttribute attribute)
    {
        var constructor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
        var signature = metadata.GetBlobReader(constructor.Signature);
        signature.ReadSignatureHeader();
        if (signature.ReadCompressedInteger() == 0)
            return string.Empty;

        var value = metadata.GetBlobReader(attribute.Value);
        if (value.Length > ReadBudget.MaxTextBytes || value.ReadUInt16() != ValueStart)
            return string.Empty;

        budget.SpendText(value.Length);
        return value.ReadSerializedString() ?? string.Empty;
    }
}
