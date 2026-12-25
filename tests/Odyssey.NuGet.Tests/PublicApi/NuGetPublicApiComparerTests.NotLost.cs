using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using static Odyssey.NuGet.PublicApi.Tests.TestPackage;

namespace Odyssey.NuGet.PublicApi.Tests;

/// <summary>Names that look gone but break no caller are not reported.</summary>
public sealed partial class NuGetPublicApiComparerTests
{
    private static readonly CustomAttributeBuilder CompilerGenerated =
        new(typeof(CompilerGeneratedAttribute).GetConstructor([])!, []);

    [Test]
    public async Task CompareAsync_HandWrittenMemberNowGenerated_ReportsNothing()
    {
        var after = Of(m =>
        {
            var record = m.DefineType("Test.Kept", PublicClass);
            record.Method("Deconstruct").SetCustomAttribute(CompilerGenerated);
            record.Method("op_Equality").SetCustomAttribute(CompilerGenerated);
            record.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(Of(m => m.Class("Test.Kept", "Deconstruct", "op_Equality")), after))).IsEmpty()
            .Because("a class that becomes a record still has them");
    }

    [Test]
    [Arguments("Equals")]
    [Arguments("ToString")]
    [Arguments("_logger")]
    [Arguments("EqualityContract")]
    public async Task CompareAsync_NameEveryTypeHasOrNobodyCalls_ReportsNothing(string name)
    {
        await Assert.That(Lines(await CompareAsync(Of(m => m.Class("Test.Kept", name)), Of(m => m.Class("Test.Kept"))))).IsEmpty();
    }

    [Test]
    [Arguments("<G>$3450")]
    [Arguments("_Hidden")]
    public async Task CompareAsync_NestedTypeNotForUsersGone_ReportsNothing(string name)
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.CreateType();
            type.DefineNestedType(name, TypeAttributes.NestedPublic).CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, Of(m => m.Class("Test.Kept"))))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_ClassBecomesAStruct_KeepsItsConstructor()
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            type.CreateType();
        });
        var after = Of(m => m.DefineType("Test.Kept", PublicClass | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, typeof(ValueType)).CreateType());

        await Assert.That(Lines(await CompareAsync(before, after))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_TypeForwarded_ReportsNothingForItOrItsNestedTypes()
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Moved", PublicClass);
            type.CreateType();
            type.DefineNestedType("Inner", TypeAttributes.NestedPublic).CreateType();
            m.Class("Test.Gone");
        });
        var after = With(("lib/net8.0/Test.dll", Raw(m =>
        {
            const TypeAttributes forwarder = (TypeAttributes)0x00200000;
            var elsewhere = m.AddAssemblyReference(m.GetOrAddString("Elsewhere"), new Version(1, 0), default, default, 0, default);
            var moved = m.AddExportedType(forwarder, m.GetOrAddString("Test"), m.GetOrAddString("Moved"), elsewhere, 0);
            m.AddExportedType(0, default, m.GetOrAddString("Inner"), moved, 0);
        })));

        await Assert.That(Lines(await CompareAsync(before, after))).IsEquivalentTo(["Test.Gone: whole type (lib/net8.0/Test.dll)"]);
    }
}
