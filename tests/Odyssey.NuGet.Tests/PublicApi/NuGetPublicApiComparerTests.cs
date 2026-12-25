using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.PublicApi.Tests.TestPackage;

namespace Odyssey.NuGet.PublicApi.Tests;

public sealed partial class NuGetPublicApiComparerTests
{
    private const MethodAttributes Virtual = MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig;

    [Test]
    public async Task CompareAsync_TypeAndMembersGone_NamesThemWithTheirFile()
    {
        var before = Of(m =>
        {
            m.Class("Test.Gone", "Run");
            var kept = m.DefineType("Test.Kept", PublicClass);
            kept.Method("Stays");
            kept.Method("Goes");
            kept.Property("Size");
            kept.DefineField("Limit", typeof(int), FieldAttributes.Public);
            kept.CreateType();
        });

        var found = await CompareAsync(before, Of(m => m.Class("Test.Kept", "Stays")));

        await Assert.That(Lines(found)).IsEquivalentTo(
            ["Test.Gone: whole type (lib/net8.0/Test.dll)", "Test.Kept: Goes, Limit, Size (lib/net8.0/Test.dll)"]);
        await Assert.That(found.NotCompared).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_OneOverloadGone_ReportsNothing()
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.Method("Run");
            type.Method("Run", parameters: typeof(int));
            type.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, Of(m => m.Class("Test.Kept", "Run"))))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_NotForUsers_ReportsNothing()
    {
        var before = Of(m =>
        {
            m.Class("Test.Internal.Gone");
            m.Class("Test.Internal.Deep.Gone");
            m.DefineType("Test.Hidden", TypeAttributes.NotPublic).CreateType();
            var kept = m.DefineType("Test.Kept", PublicClass);
            kept.Method("Private", MethodAttributes.Private);
            kept.Method("Assembly", MethodAttributes.Assembly);
            kept.Method("Generated").SetCustomAttribute(
                new CustomAttributeBuilder(typeof(CompilerGeneratedAttribute).GetConstructor([])!, []));
            kept.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, Of(m => m.Class("Test.Kept"))))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_MemberMovedToABaseType_ReportsNothing()
    {
        var before = Of(m => m.Class("Test.Derived", "Run"));
        var after = Of(m => m.DefineType("Test.Derived", PublicClass, m.Class("Test.Base", "Run")).CreateType());

        await Assert.That(Lines(await CompareAsync(before, after))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_OverrideGone_ReportsNothing()
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.Method("ToString", Virtual);
            type.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, Of(m => m.Class("Test.Kept"))))).IsEmpty();
    }

    [Test]
    [Arguments(typeof(Stream), typeof(Stream), "Test.Kept: Run (lib/net8.0/Test.dll)")]
    [Arguments(typeof(object), typeof(Stream), "")]
    [Arguments(typeof(List<int>), typeof(List<string>), "Test.Kept: Run (lib/net8.0/Test.dll)")]
    public async Task CompareAsync_BaseTypeOutsideThePackage_ReportsAMemberOnlyWhenTheBaseIsNotNew(
        Type baseBefore, Type baseAfter, string expected)
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass | TypeAttributes.Abstract, baseBefore);
            type.Method("Run");
            type.CreateType();
        });
        var after = Of(m => m.DefineType("Test.Kept", PublicClass | TypeAttributes.Abstract, baseAfter).CreateType());

        await Assert.That(string.Join('|', Lines(await CompareAsync(before, after)))).IsEqualTo(expected);
    }

    [Test]
    public async Task CompareAsync_InterfaceMemberMovedToAnotherInterface_ReportsNothing()
    {
        const MethodAttributes contract = Virtual | MethodAttributes.Abstract | MethodAttributes.NewSlot;
        var before = Of(m =>
        {
            var type = m.DefineType("Test.IRunner", PublicInterface);
            type.Method("Run", contract);
            type.CreateType();
        });
        var after = Of(m =>
        {
            var parent = m.DefineType("Test.IParent", PublicInterface);
            parent.Method("Run", contract);
            parent.CreateType();
            var type = m.DefineType("Test.IRunner", PublicInterface);
            type.AddInterfaceImplementation(parent);
            type.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, after))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_NoPublicConstructorLeft_SaysConstructor()
    {
        var before = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            type.CreateType();
        });
        var after = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.DefineDefaultConstructor(MethodAttributes.Private);
            type.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, after))).IsEquivalentTo(["Test.Kept: constructor (lib/net8.0/Test.dll)"]);
    }

    [Test]
    public async Task CompareAsync_GenericTypeWithANestedTypeGone_IsOneLineNamedAsInCSharp()
    {
        var before = Of(m =>
        {
            var outer = m.DefineType("Test.Policy`1", PublicClass);
            outer.DefineGenericParameters("TResult");
            outer.CreateType();
            var nested = outer.DefineNestedType("Builder", TypeAttributes.NestedPublic);
            nested.DefineGenericParameters("TResult");
            nested.CreateType();
        });

        await Assert.That(Lines(await CompareAsync(before, Of(_ => { }))))
            .IsEquivalentTo(["Test.Policy<TResult>: whole type (lib/net8.0/Test.dll)"]);
    }

    [Test]
    public async Task CompareAsync_NewlyObsolete_GivesTheMessage()
    {
        var before = Of(m =>
        {
            m.Class("Test.Old");
            var kept = m.DefineType("Test.Kept", PublicClass);
            kept.Method("Run");
            kept.Method("Already").SetCustomAttribute(Obsolete("Use Other."));
            kept.CreateType();
        });
        var after = Of(m =>
        {
            var old = m.DefineType("Test.Old", PublicClass);
            old.SetCustomAttribute(Obsolete("Use\n New."));
            old.CreateType();
            var kept = m.DefineType("Test.Kept", PublicClass);
            kept.Method("Run");
            kept.Method("Run", parameters: typeof(int)).SetCustomAttribute(Obsolete("Use Run()."));
            kept.Method("Already").SetCustomAttribute(Obsolete("Use Other."));
            kept.Method("Born").SetCustomAttribute(Obsolete("Never use."));
            kept.CreateType();
        });

        var found = await CompareAsync(before, after);

        await Assert.That(found.Obsoleted).IsEquivalentTo(
            ["Test.Old is now obsolete. Use New.", "Test.Kept: now obsolete: Run (some overloads). Use Run()."]);
        await Assert.That(Lines(found)).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_ObsoleteMarkFromTheCompiler_IsLeftOut()
    {
        var after = Of(m =>
        {
            var type = m.DefineType("Test.Kept", PublicClass);
            type.SetCustomAttribute(Obsolete(
                "Types with embedded references are not supported in this version of your compiler."));
            type.CreateType();
        });

        await Assert.That((await CompareAsync(Of(m => m.Class("Test.Kept")), after)).Obsoleted).IsEmpty();
    }

    private static IEnumerable<string> Lines(PublicApiComparison found) =>
        found.Removed.Select(r => $"{r.Type}: {(r.IsWholeType ? "whole type" : string.Join(", ", r.Members))} ({r.File})");

    private static async Task<PublicApiComparison> CompareAsync(byte[] before, byte[] after) =>
        (await AskAsync(new Dictionary<string, byte[]> { ["1.0.0"] = before, ["2.0.0-beta"] = after }))!;

    private static Task<PublicApiComparison?> AskAsync(IReadOnlyDictionary<string, byte[]> packages) =>
        AskAsync(version => packages.TryGetValue(version, out var found)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(found) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));

    /// <summary>Compares 1.0.0 with 2.0.0-Beta on a feed that answers each version's package with <paramref name="serve"/>.</summary>
    private static Task<PublicApiComparison?> AskAsync(
        Func<string, HttpResponseMessage> serve, string packagesUrl = "https://feed.example/packages/", List<HttpRequestMessage>? sent = null)
    {
        const string feed = "https://feed.example/v3/index.json";
        var index = $$"""{"version":"3.0.0","resources":[{"@id":"{{packagesUrl}}","@type":"PackageBaseAddress/3.0.0"}]}""";
        var http = new StubHandler(request =>
        {
            sent?.Add(request);
            var url = request.RequestUri!.AbsoluteUri;
            if (url == feed)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(index) };

            return new[] { "1.0.0", "2.0.0-beta" }.FirstOrDefault(v => url == $"{packagesUrl}test.pkg/{v}/test.pkg.{v}.nupkg") is { } version
                ? serve(version)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var clients = new SingleClientHttpClientFactory(new HttpClient(http));
        var comparer = new NuGetPublicApiComparer(
            clients, new NuGetServiceIndex(clients, TimeProvider.System, NullLogger<NuGetServiceIndex>.Instance), NullLogger<NuGetPublicApiComparer>.Instance);
        return comparer.CompareAsync(
            new SourceDescriptor(ScanSourceType.NuGet, feed, new AuthCredential("secret", CredentialScheme.BearerToken), "Test.Pkg"), "1.0.0", "2.0.0-Beta", CancellationToken.None);
    }
}
