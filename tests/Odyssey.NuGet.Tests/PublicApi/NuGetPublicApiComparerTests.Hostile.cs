using System.Reflection;
using System.Reflection.Metadata.Ecma335;
using Odyssey.Abstractions.Reporting;
using static Odyssey.NuGet.PublicApi.Tests.TestPackage;

namespace Odyssey.NuGet.PublicApi.Tests;

/// <summary>A package made to take hours or gigabytes to read is given up on.</summary>
public sealed partial class NuGetPublicApiComparerTests
{
    private const string Unreadable = "the package file of 2.0.0-Beta could not be read";

    [Test]
    public async Task CompareAsync_TypesNestedInEachOther_SaysItCouldNotBeRead()
    {
        var hostile = With(("lib/net8.0/Test.dll", Raw(m =>
        {
            var types = new[] { "A", "B" }
                .Select(name => m.AddTypeDefinition(
                    TypeAttributes.NestedPublic, default, m.GetOrAddString(name), default,
                    MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1)))
                .ToArray();
            m.AddNestedType(types[0], types[1]);
            m.AddNestedType(types[1], types[0]);
        })));

        await Assert.That((await CompareAsync(hostile, hostile)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_UnpacksToTooMuch_SaysItCouldNotBeRead()
    {
        var bomb = With(("lib/net8.0/Test.dll", new byte[PackageLibraries.MaxUnpackedBytes + 1]));

        await Assert.That((await CompareAsync(bomb, bomb)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_ManyObsoleteMessages_CountsTheRest()
    {
        const int types = 150;
        string[] names = [.. Enumerable.Range(0, types).Select(i => $"Test.T{i}")];
        var before = Of(m =>
        {
            foreach (var name in names)
                m.Class(name);
        });
        var after = Of(m =>
        {
            foreach (var name in names)
            {
                var type = m.DefineType(name, PublicClass);
                type.SetCustomAttribute(Obsolete(name));
                type.CreateType();
            }
        });

        var found = await CompareAsync(before, after);

        await Assert.That(found.Obsoleted.Count).IsEqualTo(PackageApiExtensions.MaxObsoleteLines + 1);
        await Assert.That(found.Obsoleted[^1]).IsEqualTo($"{types - PackageApiExtensions.MaxObsoleteLines} more lines on obsolete names left out.");
    }

    [Test]
    public async Task CompareAsync_NameTooLongToBeReal_SaysItCouldNotBeRead()
    {
        var hostile = Of(m => m.Class($"Test.{new string('a', ReadBudget.MaxTextBytes + 1)}"));

        await Assert.That((await CompareAsync(hostile, hostile)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_PathTooLongToBeReal_SaysItCouldNotBeRead()
    {
        var hostile = With(($"lib/net8.0/{new string('a', ReadBudget.MaxTextBytes)}.dll", WithRun));

        await Assert.That((await CompareAsync(hostile, hostile)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    [Arguments(PackageApi.MaxAncestors - 1, false)]
    [Arguments(PackageApi.MaxAncestors + 1, true)]
    public async Task CompareAsync_LongInheritanceChain_IsWalkedOnlyToTheLimit(int types, bool isRefused)
    {
        byte[] Chain(string method) => Of(m =>
        {
            Type parent = typeof(object);
            for (var i = 0; i < types; i++)
            {
                var type = m.DefineType($"Test.T{i}", PublicClass, parent);
                type.Method(method);
                type.CreateType();
                parent = type;
            }
        });

        var found = await CompareAsync(Chain("Old"), Chain("New"));

        await Assert.That(found.NotCompared.Length > 0).IsEqualTo(isRefused);
    }

    [Test]
    public async Task CompareAsync_ObsoleteMessageTooLongToBeReal_IsLeftOut()
    {
        var after = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.SetCustomAttribute(Obsolete(new string('a', ReadBudget.MaxTextBytes)));
            type.CreateType();
        });

        var found = await CompareAsync(Of(m => m.Class("Test.Kept")), after);

        await Assert.That(found.Obsoleted).IsEquivalentTo(["Test.Kept is now obsolete."]);
    }

    [Test]
    public async Task CompareAsync_ListTooLongToKeep_SaysSo()
    {
        const int nameLength = 2000;
        var before = Of(m => m.Class(
            "Test.Kept",
            [.. Enumerable.Range(0, (PublicApiComparison.MaxLength / nameLength) + 1).Select(i => $"M{i}".PadRight(nameLength, 'a'))]));

        await Assert.That((await CompareAsync(before, Of(m => m.Class("Test.Kept")))).NotCompared)
            .IsEqualTo("the list of removed names is too long");
    }

    [Test]
    [Arguments(PackageLibraries.MaxFrameworks, "")]
    [Arguments(PackageLibraries.MaxFrameworks + 1, Unreadable)]
    public async Task CompareAsync_ManyFrameworks_IsReadOnlyToTheLimit(int frameworks, string notCompared)
    {
        var package = With([.. Enumerable.Range(10, frameworks).Select(version => ($"lib/net{version}.0/Test.dll", WithRun))]);

        await Assert.That((await CompareAsync(package, package)).NotCompared).IsEqualTo(notCompared);
    }

    [Test]
    public async Task CompareAsync_ManyAssemblies_SaysItCouldNotBeRead()
    {
        var package = With([.. Enumerable.Range(0, PackageLibraries.MaxAssemblies + 1).Select(i => ($"lib/net8.0/{i}.dll", WithRun))]);

        await Assert.That((await CompareAsync(package, package)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_PropertyClaimedByTwoTypes_SaysItCouldNotBeRead()
    {
        var hostile = With(("lib/net8.0/Test.dll", Raw(m =>
        {
            var types = new[] { "A", "B", "C" }
                .Select(name => m.AddTypeDefinition(
                    TypeAttributes.Public, default, m.GetOrAddString(name), default,
                    MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1)))
                .ToArray();
            m.AddProperty(PropertyAttributes.None, m.GetOrAddString("Size"), m.GetOrAddBlob(new byte[] { 8, 0, 8 }));
            m.AddPropertyMap(types[0], MetadataTokens.PropertyDefinitionHandle(1));
            m.AddPropertyMap(types[1], MetadataTokens.PropertyDefinitionHandle(2));
            m.AddPropertyMap(types[2], MetadataTokens.PropertyDefinitionHandle(1));
        })));

        await Assert.That((await CompareAsync(hostile, hostile)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task SpendSearch_BigTableSearchedForEveryType_RunsOut()
    {
        const int rows = 1_000_000;
        var budget = new ReadBudget();

        await Assert.That(() =>
        {
            for (var type = 0; type < rows; type++)
                budget.SpendSearch(rows);
        }).Throws<BadImageFormatException>();
    }

    [Test]
    public async Task CompareAsync_NestedNamesTooLongTogether_SaysItCouldNotBeRead()
    {
        var part = new string('a', (ReadBudget.MaxTextBytes / 2) + 1);
        var hostile = Of(m =>
        {
            var type = m.DefineType(part, PublicClass);
            type.CreateType();
            type.DefineNestedType(part, TypeAttributes.NestedPublic).CreateType();
        });

        await Assert.That((await CompareAsync(hostile, hostile)).NotCompared).IsEqualTo(Unreadable)
            .Because("the full name is written again on every line about the type");
    }

    [Test]
    public async Task Ancestry_InterfacesThatAllExtendEachOther_RunsOut()
    {
        const int walks = 1000;
        string[] names = [.. Enumerable.Range(0, PackageApi.MaxAncestors / 2).Select(i => $"Test.I{i}")];
        var types = names.ToDictionary(
            name => name,
            name => new ApiType(name, name, names, new Dictionary<string, ApiMember>(), null) { File = "lib/net8.0/Test.dll" });
        var api = new PackageApi(types, new HashSet<string>(), new ReadBudget());

        await Assert.That(() =>
        {
            for (var walk = 0; walk < walks; walk++)
                api.Ancestry(types[names[0]]);
        }).Throws<BadImageFormatException>();
    }

    [Test]
    public async Task Counted_RowsNobodyKeeps_StillRunOut()
    {
        var budget = new ReadBudget();

        await Assert.That(() => budget.Counted(Enumerable.Repeat(0, int.MaxValue)).Count(row => row > 0))
            .Throws<BadImageFormatException>()
            .Because("many types may claim one range of private members, which are read each time");
    }
}
