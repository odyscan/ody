using System.Diagnostics;
using Odyssey.Abstractions.Reporting;
using static Odyssey.Npm.PublicApi.Tests.TestTarball;

namespace Odyssey.Npm.PublicApi.Tests;

/// <summary>A package made to break the reader, or to take hours, is given up on.</summary>
public sealed partial class NpmPublicApiComparerTests
{
    private const int TooDeep = TypeReader.MaxDepth + 1;

    public static IEnumerable<string> HostileTypes()
    {
        yield return "export declare const a: 1; /* no end";
        yield return "export declare const a: 'no end";
        yield return "export type A = `no ${end";
        yield return $"export declare const {new string('a', TypeScriptLexer.MaxNameLength + 1)}: 1;";
        yield return $"export type A = {string.Concat(Enumerable.Repeat("(", 100_000))}";
        yield return $"export type A = {string.Concat(Enumerable.Repeat("Partial<", TooDeep))}";
        yield return string.Concat(Enumerable.Repeat("export namespace a {", TooDeep));
        yield return $"export namespace a{string.Concat(Enumerable.Repeat(".a", TooDeep))} {{}}";
    }

    [Test]
    [MethodDataSource(nameof(HostileTypes))]
    public async Task CompareAsync_HostileTypes_SaysTheyCouldNotBeRead(string types)
    {
        await Assert.That((await CompareAsync(Types(One), Types(types))).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_NamesThatStandForEachOther_SaysTheyCouldNotBeRead()
    {
        const string types = "import a = b; import b = a; export { a };";

        await Assert.That((await CompareAsync(Types(types), Types(types))).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    [Arguments("export")]
    [Arguments("import a = require('./index'); export = a;")]
    [Arguments("}}} ) ] > export declare const kept: 1;")]
    [Arguments("export declare class")]
    [Arguments("export { a as")]
    [Arguments("import {")]
    [Arguments("export interface A { [")]
    [Arguments("export type A<T")]
    [Arguments("export enum A { a = (")]
    [Arguments("export declare const a:")]
    public async Task CompareAsync_CutOffTypes_Ends(string types)
    {
        await Assert.That((await CompareAsync(Types(types), Types(types))).Removed).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_ModulesThatPassEachOtherOn_Ends()
    {
        var circular = Of(
            ("package.json", "{}"), ("index.d.ts", "export * from './b'; export declare const a: 1;"),
            ("b.d.ts", "export * from './index'; export interface B extends C { b: 1 } interface C extends B { c: 1 }"));

        await Assert.That(Lines(await CompareAsync(circular, circular))).IsEmpty();
    }

    [Test]
    [Arguments("not json")]
    [Arguments("")]
    public async Task CompareAsync_BrokenPackageJson_SaysItCouldNotBeRead(string manifest)
    {
        await Assert.That((await CompareAsync(Types(One), Of(("package.json", manifest), ("index.d.ts", One)))).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_TooManyTokens_SaysTheyCouldNotBeRead()
    {
        var types = Types(new string(';', TypeScriptLexer.MaxTokens + 1));

        await Assert.That((await CompareAsync(Types(One), types)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_ManyTypesInheritALongList_SaysTheyCouldNotBeRead()
    {
        var members = Repeated(6_000, i => $"m{i}:1;");
        var types = Types($"export interface Base {{ {members} }} {Repeated(6_000, i => $"export interface T{i} extends Base {{}}")}");

        await Assert.That((await CompareAsync(types, types)).NotCompared).IsEqualTo(Unreadable)
            .Because("a small file would otherwise ask for millions of names");
    }

    [Test]
    public async Task CompareAsync_ManyNamesForAListOfHiddenOnes_SaysTheyCouldNotBeRead()
    {
        var hidden = Repeated(6_000, i => $"const _{i}:1;");
        var aliases = Repeated(3_000, i => $"a as b{i},");

        var found = await CompareAsync(
            Types($"declare namespace a {{ {hidden} }} export {{ {aliases} }};"),
            Types(Repeated(3_000, i => $"export declare namespace b{i} {{ const a: 1; }}")));

        await Assert.That(found.NotCompared).IsEqualTo(Unreadable).Because("the whole list is walked again for each name");
    }

    [Test]
    public async Task CompareAsync_ManyTypesExtendALongUnknownName_SaysTheyCouldNotBeRead()
    {
        var name = $"import('other'){string.Concat(Enumerable.Repeat(".a", 20_000))}";
        var types = Types($"export type Base = {name}; {Repeated(6_000, i => $"export interface T{i} extends Base {{}}")}");

        await Assert.That((await CompareAsync(types, types)).NotCompared).IsEqualTo(Unreadable)
            .Because("the name is written again for each type");
    }

    [Test]
    public async Task CompareAsync_ManyDeprecatedMembersOfALongTypeName_SaysTheListIsTooLong()
    {
        var type = new string('a', TypeScriptLexer.MaxNameLength);
        var count = (PublicApiComparison.MaxLength / type.Length) + 1;

        var found = await CompareAsync(
            Types($"export interface {type} {{ {Repeated(count, i => $"m{i}:1;")} }}"),
            Types($"export interface {type} {{ {Repeated(count, i => $"/** @deprecated {i} */ m{i}:1;")} }}"));

        await Assert.That(found.NotCompared).IsEqualTo("the list of removed names is too long")
            .Because("each message has its own line, which repeats the type's name");
    }

    /// <summary>Each took from 10 seconds to a minute when the time grew with the square of the count.</summary>
    [Test]
    [Arguments("namespace blocks")]
    [Arguments("aliases of a name declared often")]
    [Arguments("imports of the package itself")]
    public async Task CompareAsync_ManyOfOneThing_EndsSoon(string what)
    {
        const int many = 60_000;
        var declared = Repeated(many, _ => "interface a{}");
        var types = Types(what switch
        {
            "namespace blocks" => $"{declared}{Repeated(many, _ => "namespace a{}")}export {{ a as b }};",
            "imports of the package itself" => Repeated(many, i => $"import 'test/{i}';"),
            _ => $"{declared}export {{ {Repeated(many, i => $"a as b{i},")} }};",
        });
        var started = Stopwatch.GetTimestamp();

        await CompareAsync(types, types);

        await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task CompareAsync_ManyFilesInTheTopFolder_EndsSoon()
    {
        var package = Of([("package.json", "{}"), .. Enumerable.Range(0, 30_000).Select(i => ($"f{i}.d.ts", ""))]);
        var started = Stopwatch.GetTimestamp();

        await CompareAsync(package, package);

        await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task CompareAsync_ListTooLongToKeep_SaysSo()
    {
        var names = Repeated(3_000, i => $"m{i}:1;");
        var aliases = Repeated(3_000, i => $"A as B{i},");

        var found = await CompareAsync(
            Types($"interface A {{ {names} }} export {{ {aliases} }};"),
            Types($"{Repeated(3_000, i => $"export interface B{i} {{}}")}"));

        await Assert.That(found.NotCompared).IsEqualTo("the list of removed names is too long");
    }

    [Test]
    public async Task CompareAsync_TooManyTypeDefinitions_SaysTheyCouldNotBeRead()
    {
        var package = Of(("package.json", "{}"), ("index.d.ts", new string(' ', (int)PackageFiles.MaxKeptBytes + 1)));

        await Assert.That((await CompareAsync(Types(One), package)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_PackageJsonTooBig_SaysItCouldNotBeRead()
    {
        var manifest = $"{{\"a\":\"{new string('a', PackageFiles.MaxManifestBytes)}\"}}";

        await Assert.That((await CompareAsync(Types(One), Of(("package.json", manifest), ("index.d.ts", One)))).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_FileMetadataTooBig_SaysItCouldNotBeRead()
    {
        var package = WithMetadata(new string('a', PackageFiles.MaxHeaderBytes), ("index.d.ts", One));

        await Assert.That((await CompareAsync(Types(One), package)).NotCompared).IsEqualTo(Unreadable)
            .Because("it is read into memory whole before the file it is about");
    }

    [Test]
    public async Task CompareAsync_BigFileBetweenTheTypes_IsSkipped()
    {
        var big = ("bundle.js", new string('a', PackageFiles.MaxHeaderBytes * 2));

        var found = await CompareAsync(
            Of(("package.json", "{}"), big, ("index.d.ts", One)), Of(("package.json", "{}"), big, ("index.d.ts", Two)));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: gone (index.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_PathTooLongToBeReal_SaysItCouldNotBeRead()
    {
        var package = Of(("package.json", "{}"), ("index.d.ts", One), (new string('a', PackageFiles.MaxPathLength + 1), ""));

        await Assert.That((await CompareAsync(Types(One), package)).NotCompared).IsEqualTo(Unreadable);
    }

    [Test]
    public async Task CompareAsync_PathsThatLeaveThePackage_LeadNowhere()
    {
        var package = Of(
            ("package.json", """{"types":"../../index.d.ts"}"""), ("index.d.ts", "export * from '../../other'; export * from './link';"),
            ("../other.d.ts", One));

        await Assert.That((await CompareAsync(package, package)).Removed).IsEmpty();
    }

    [Test]
    public async Task Read_MoreThanTheLimit_Throws()
    {
        await Assert.That(() =>
        {
            using var stream = new LimitedReadStream(new MemoryStream(new byte[11]), limit: 10);
            stream.CopyTo(Stream.Null);
        }).Throws<InvalidDataException>().Because("a small package file can unpack to gigabytes");
    }

    private static string Repeated(int times, Func<int, string> text) =>
        string.Concat(Enumerable.Range(0, times).Select(text));
}
