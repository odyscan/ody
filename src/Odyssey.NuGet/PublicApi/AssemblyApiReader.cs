using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Odyssey.NuGet.PublicApi;

/// <summary>Reads the public API from an assembly's metadata. The assembly is never loaded, so none of its code runs.</summary>
internal sealed class AssemblyApiReader
{
    /// <summary>What every type has from <see cref="object"/>, and the one a record adds for its own use.</summary>
    private static readonly HashSet<string> NeverMissed = new(StringComparer.Ordinal)
    {
        nameof(Equals), nameof(GetHashCode), nameof(GetType), nameof(ToString), nameof(ReferenceEquals), nameof(MemberwiseClone),
        "Finalize", "EqualityContract",
    };

    private readonly MetadataReader _metadata;
    private readonly MetadataNames _names;
    private readonly MetadataAttributes _attributes;
    private readonly string _file;
    private readonly ReadBudget _budget;
    private readonly HashSet<EntityHandle> _read = [];

    public AssemblyApiReader(MetadataReader metadata, string file, ReadBudget budget)
    {
        _metadata = metadata;
        _names = new MetadataNames(metadata, budget);
        _attributes = new MetadataAttributes(metadata, _names, budget);
        _file = file;
        _budget = budget;
    }

    public IEnumerable<ApiType> Types() =>
        _budget.Counted(_metadata.TypeDefinitions)
            .Select(_names.Nesting)
            .Where(nesting => nesting.All(IsVisible))
            .Select(Read);

    /// <summary>The types this assembly used to have and now names in another one.</summary>
    public IEnumerable<string> Forwarded() =>
        _budget.Counted(_metadata.ExportedTypes)
            .Select(_metadata.GetExportedType)
            .Where(type => type.IsForwarder)
            .Select(type => _names.InNamespace(type.Namespace, _names.Text(type.Name)));

    private ApiType Read(IReadOnlyList<TypeDefinition> nesting)
    {
        _budget.SpendText(_file.Length);
        var type = nesting[^1];
        var name = _names.NameOf(nesting);
        var displayName = _names.DisplayNameOf(nesting);
        _budget.SpendText(name.Length);
        _budget.SpendText(displayName.Length);
        return new ApiType(
            name,
            displayName,
            [.. Bases(type)],
            Members(type),
            _attributes.ObsoleteMessage(type.GetCustomAttributes()))
        {
            File = _file,
        };
    }

    private IEnumerable<string> Bases(TypeDefinition type)
    {
        if (type.Attributes.HasFlag(TypeAttributes.Interface))
            return _budget.Counted(type.GetInterfaceImplementations()).Select(i => _names.NameOf(_metadata.GetInterfaceImplementation(i).Interface));

        return type.BaseType.IsNil ? [] : [_names.NameOf(type.BaseType)];
    }

    private Dictionary<string, ApiMember> Members(TypeDefinition type)
    {
        var members = new Dictionary<string, ApiMember>(StringComparer.Ordinal);
        foreach (var (name, member) in Methods(type).Concat(Fields(type)).Concat(Properties(type)).Concat(Events(type)))
            members[name] = members.TryGetValue(name, out var overloads) ? overloads.With(member) : member;

        return members;
    }

    private IEnumerable<(string Name, ApiMember Member)> Methods(TypeDefinition type) =>
        from method in _budget.Counted(type.GetMethods()).Select(_metadata.GetMethodDefinition)
        where IsVisible(method.Attributes)
        let name = _names.Text(method.Name)
        where !IsAccessor(method, name)
        let attributes = method.GetCustomAttributes()
        select (name, Member(name, !IsOverride(method.Attributes) && !_attributes.IsCompilerGenerated(attributes), attributes));

    private IEnumerable<(string Name, ApiMember Member)> Fields(TypeDefinition type) =>
        from field in _budget.Counted(type.GetFields()).Select(_metadata.GetFieldDefinition)
        where !field.Attributes.HasFlag(FieldAttributes.SpecialName)
            && (field.Attributes & FieldAttributes.FieldAccessMask)
                is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem
        let name = _names.Text(field.Name)
        select (name, Member(name, isWritten: true, field.GetCustomAttributes()));

    private IEnumerable<(string Name, ApiMember Member)> Properties(TypeDefinition type) =>
        from property in Listed(TableIndex.PropertyMap, () => type.GetProperties(), handle => handle).Select(_metadata.GetPropertyDefinition)
        let accessors = property.GetAccessors()
        from member in ByAccessor(property.Name, property.GetCustomAttributes(), accessors.Getter, accessors.Setter)
        select member;

    private IEnumerable<(string Name, ApiMember Member)> Events(TypeDefinition type) =>
        from raised in Listed(TableIndex.EventMap, () => type.GetEvents(), handle => handle).Select(_metadata.GetEventDefinition)
        from member in ByAccessor(raised.Name, raised.GetCustomAttributes(), raised.GetAccessors().Adder)
        select member;

    /// <summary>
    /// What <paramref name="map"/> lists for one type. Metadata finds the type's row by reading the whole table, and an
    /// item's accessors may be many, so only a hostile assembly has two types that list the same one.
    /// </summary>
    private IEnumerable<T> Listed<T>(TableIndex map, Func<IEnumerable<T>> list, Func<T, EntityHandle> handleOf)
    {
        _budget.SpendSearch(_metadata.GetTableRowCount(map));
        foreach (var item in _budget.Counted(list()))
        {
            if (!_read.Add(handleOf(item)))
                throw new BadImageFormatException("Two types claim the same property or event.");

            yield return item;
        }
    }

    /// <summary>A property or event as its first visible accessor shows it, or nothing when none is visible.</summary>
    private IEnumerable<(string Name, ApiMember Member)> ByAccessor(
        StringHandle handle, CustomAttributeHandleCollection attributes, params IEnumerable<MethodDefinitionHandle> accessors) =>
        from accessor in accessors
            .Where(accessor => !accessor.IsNil)
            .Select(accessor => _metadata.GetMethodDefinition(accessor).Attributes)
            .Where(IsVisible)
            .Take(1)
        let name = _names.Text(handle)
        select (name, Member(name, !IsOverride(accessor), attributes));

    /// <param name="name">Its name.</param>
    /// <param name="isWritten">False for an override and for what the compiler adds by itself.</param>
    /// <param name="attributes">Its attributes.</param>
    private ApiMember Member(string name, bool isWritten, CustomAttributeHandleCollection attributes)
    {
        var message = _attributes.ObsoleteMessage(attributes);
        return new ApiMember(
            isWritten && !name.StartsWith('_') && !NeverMissed.Contains(name), 1, message is null ? 0 : 1, message ?? string.Empty);
    }

    private static bool IsAccessor(MethodDefinition method, string name) =>
        method.Attributes.HasFlag(MethodAttributes.SpecialName)
        && (name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal)
            || name.StartsWith("add_", StringComparison.Ordinal) || name.StartsWith("remove_", StringComparison.Ordinal));

    private static bool IsOverride(MethodAttributes attributes) =>
        attributes.HasFlag(MethodAttributes.Virtual) && !attributes.HasFlag(MethodAttributes.NewSlot);

    private static bool IsVisible(TypeDefinition type) =>
        (type.Attributes & TypeAttributes.VisibilityMask)
            is TypeAttributes.Public or TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem;

    private static bool IsVisible(MethodAttributes attributes) =>
        (attributes & MethodAttributes.MemberAccessMask)
            is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem;
}
