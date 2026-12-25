using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Odyssey.NuGet.PublicApi.Tests;

/// <summary>Builds package files in memory, with assemblies that hold only the types a test needs.</summary>
internal static class TestPackage
{
    public const TypeAttributes PublicClass = TypeAttributes.Public | TypeAttributes.Class;

    public const TypeAttributes PublicInterface = TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract;

    private const MethodAttributes PublicMethod = MethodAttributes.Public | MethodAttributes.HideBySig;

    /// <summary>A package with one assembly for net8.0.</summary>
    public static byte[] Of(Action<ModuleBuilder> declare) => With(("lib/net8.0/Test.dll", Assembly(declare)));

    public static byte[] With(params (string Path, byte[] Content)[] files)
    {
        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create))
        {
            foreach (var (path, content) in files)
            {
                using var file = zip.CreateEntry(path).Open();
                file.Write(content);
            }
        }

        return package.ToArray();
    }

    public static byte[] Assembly(Action<ModuleBuilder> declare)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("Test"), typeof(object).Assembly);
        declare(assembly.DefineDynamicModule("Test"));
        using var saved = new MemoryStream();
        assembly.Save(saved);
        return saved.ToArray();
    }

    /// <summary>An assembly from metadata rows, for what a compiler never writes.</summary>
    public static byte[] Raw(Action<MetadataBuilder> declare)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("Test.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("Test"), new Version(1, 0), default, default, 0, AssemblyHashAlgorithm.None);
        metadata.AddTypeDefinition(
            default, default, metadata.GetOrAddString("<Module>"), default,
            MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
        declare(metadata);
        var file = new BlobBuilder();
        new ManagedPEBuilder(
            PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata, suppressValidation: true), new BlobBuilder())
            .Serialize(file);
        return file.ToArray();
    }

    extension(ModuleBuilder module)
    {
        /// <summary>A public class with a public method per name in <paramref name="methods"/>.</summary>
        public TypeBuilder Class(string name, params string[] methods)
        {
            var type = module.DefineType(name, PublicClass);
            foreach (var method in methods)
                type.Method(method);
            type.CreateType();
            return type;
        }
    }

    extension(TypeBuilder type)
    {
        public MethodBuilder Method(string name, MethodAttributes attributes = PublicMethod, params Type[] parameters)
        {
            var method = type.DefineMethod(name, attributes, typeof(void), parameters);
            if (!attributes.HasFlag(MethodAttributes.Abstract))
                method.GetILGenerator().Emit(OpCodes.Ret);
            return method;
        }

        public TypeBuilder Property(string name)
        {
            var getter = type.Method($"get_{name}", PublicMethod | MethodAttributes.SpecialName);
            type.DefineProperty(name, PropertyAttributes.None, typeof(int), null).SetGetMethod(getter);
            return type;
        }
    }

    public static CustomAttributeBuilder Obsolete(string message) =>
        new(typeof(ObsoleteAttribute).GetConstructor([typeof(string)])!, [message]);
}
