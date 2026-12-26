using Odyssey.Abstractions.Reporting;
using static Odyssey.Npm.PublicApi.Tests.TestTarball;

namespace Odyssey.Npm.PublicApi.Tests;

public sealed partial class NpmPublicApiComparerTests
{
    [Test]
    public async Task CompareAsync_ExportsAndMembersGone_NamesThemWithTheirFile()
    {
        var found = await CompareAsync(
            Types("""
                export declare function useGone(): void;
                export declare const Gone: number;
                export interface Options { kept: string; lost?: number; 'quoted-lost': string; }
                export declare class Client { run(): void; stop(): void; static create(): Client; private secret; }
                export declare enum Level { Low = 1 << 0, High = 2 }
                """),
            Types("""
                export interface Options { kept: string }
                export declare class Client { run(): void }
                export declare enum Level { Low = 1 }
                """));

        await Assert.That(Lines(found)).IsEquivalentTo(
        [
            "test: Gone, useGone (index.d.ts)",
            "Options: lost, quoted-lost (index.d.ts)",
            "Client: create, stop (index.d.ts)",
            "Level: High (index.d.ts)",
        ]);
        await Assert.That(found.Removed[0].IsImportPath).IsTrue();
        await Assert.That(found.NotCompared).IsEmpty();
    }

    [Test]
    [Arguments("/** @internal */ export declare const gone: number;")]
    [Arguments("export declare const _gone: number;")]
    [Arguments("export declare const ɵgone: number;")]
    [Arguments("declare const gone: number;")]
    public async Task CompareAsync_NotForUsers_ReportsNothing(string declaration)
    {
        var found = await CompareAsync(Types($"{declaration} export {{}};"), Types("export declare const kept: number;"));

        await Assert.That(Lines(found)).IsEmpty();
    }

    [Test]
    [Arguments("export * from './inner';")]
    [Arguments("export { a, b } from './inner.js';")]
    [Arguments("import { a, b } from './inner'; export { a, b };")]
    [Arguments("import * as inner from './inner'; import a = inner.a; export { a }; export { b } from './inner';")]
    [Arguments("export { x as a, y as b } from './chunk-x1.d.ts';")]
    public async Task CompareAsync_ExportsMovedToAnotherFile_ReportsNothing(string index)
    {
        var after = Of(
            ("package.json", """{"types":"index.d.ts"}"""),
            ("index.d.ts", index),
            ("inner.d.ts", "export declare const a: number; export interface b { one: string }"),
            ("chunk-x1.d.ts", "declare const p: number; interface q { one: string } export { p as x, type q as y };"));

        await Assert.That(Lines(await CompareAsync(
            Types("export declare const a: number; export interface b { one: string }"), after))).IsEmpty();
    }

    [Test]
    [Arguments("export * from 'other';", "export declare const kept: number;", "test: gone (index.d.ts)")]
    [Arguments("export * from 'other';", "export * from 'other';", "test: gone (index.d.ts)")]
    [Arguments("", "export * from 'other';", "")]
    [Arguments("", "export * from './missing';", "")]
    [Arguments("", "export * from 'other'; declare module 'other' { interface Added {} }", "")]
    public async Task CompareAsync_ReExportsAnotherPackage_ReportsANameOnlyWhenThatIsNotNew(string before, string after, string expected)
    {
        var found = await CompareAsync(Types($"export declare const gone: number; {before}"), Types(after));

        await Assert.That(string.Join('|', Lines(found))).IsEqualTo(expected);
    }

    [Test]
    [Arguments("interface Base { lost: string } export interface Options extends Base { kept: string }")]
    [Arguments("export type Options = { kept: string } & Base; type Base = Partial<{ lost: string }>;")]
    [Arguments("export type Options = Omit<Base, 'kept'>; interface Base { lost: string; kept: string }")]
    [Arguments("export type Options = { kept: string } | { lost: string };")]
    [Arguments("export type Options<T = {}> = T & { kept: string };")]
    [Arguments("export type Options = { [K in Keys]: string }; type Keys = 'kept' | 'lost';")]
    [Arguments("export type Options = Stringified<Base>; type Stringified<T> = { [K in keyof T]: string }; interface Base {}")]
    [Arguments("export interface Options extends Outside { kept: string }")]
    [Arguments("import { Outside } from 'other'; export interface Options extends Outside { kept: string }")]
    [Arguments("export interface Options { kept: string; [key: string]: unknown }")]
    [Arguments("export type Options = Base['options']; interface Base { options: {} }")]
    [Arguments("export type Options = () => { kept: string };")]
    [Arguments("export { Options } from 'other';")]
    [Arguments("export type Options = { -readonly [K in Keys]: string }; type Keys = 'lost';")]
    [Arguments("export interface Options { kept: string; ['lost']: string }")]
    public async Task CompareAsync_MemberMayStillBeThere_ReportsNothing(string after)
    {
        await Assert.That(Lines(await CompareAsync(Types("export interface Options { kept: string; lost: string }"), Types(after)))).IsEmpty();
    }

    [Test]
    [Arguments("export interface Options extends Record<string, any> { lost: string }", "export interface Options {}")]
    [Arguments("export type Options = Base & { kept: string }; interface Base { lost: string } export {};", "export type Options = Base & { kept: string }; interface Base {}")]
    [Arguments("export type Options = Readonly<{ lost: string }>", "export type Options = { kept: string }")]
    [Arguments("export declare class Options { get lost(): string }", "export interface Options { kept: string }")]
    [Arguments("export type Options = Omit<Base, 'x'> & { lost: string }; interface Base { x: 1 }", "export type Options = Omit<Base, 'x'>; interface Base { x: 1 }")]
    public async Task CompareAsync_BothVersionsSpellOutTheMembers_ReportsTheLostOne(string before, string after)
    {
        await Assert.That(Lines(await CompareAsync(Types(before), Types(after)))).IsEquivalentTo(["Options: lost (index.d.ts)"]);
    }

    [Test]
    [Arguments("export declare class Failure extends Error { message: string }", "export declare class Failure extends Error { }")]
    [Arguments("export interface Options { [key: string]: any; lost: 1 }", "export interface Options { [key: string]: any }")]
    [Arguments("export type Options = { id: string }[];", "export type Options = { items: string };")]
    [Arguments("export type Options = { id: string }['id'];", "export type Options = { items: string };")]
    [Arguments("export default class Foo {}", "export default class Bar {}")]
    [Arguments("export default function foo(): void;", "export default function bar(): void;")]
    [Arguments("declare namespace F { const a: 1; } export = F;", "declare const F: { a: 1 }; export = F;")]
    [Arguments("declare namespace F { const a: 1; } export = F;", "declare class F { static a: 1 } export = F;")]
    [Arguments("declare const own: 1; export declare const a: 1;", "declare const own: 1; export declare const a: 1; export {};")]
    [Arguments("export interface A {\n is: string\n a: string\n}", "export interface A {\n a: string\n is: string\n}")]
    public async Task CompareAsync_NothingLostForUsers_ReportsNothing(string before, string after)
    {
        await Assert.That(Lines(await CompareAsync(Types(before), Types(after)))).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_ExportAssignmentToAPlainFunction_ReportsTheNamesOfTheOldNamespace()
    {
        var found = await CompareAsync(
            Types("declare function f(): void; declare namespace f { const gone: 1; } export = f;"),
            Types("declare function f(): void; export = f;"));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: gone (index.d.ts)"]);
    }

    [Test]
    [Arguments("declare module './d/t' { interface Options { moved: 1 } }")]
    [Arguments("declare module 'test' { interface Options { moved: 1 } interface Added { one: 1 } }")]
    public async Task CompareAsync_ModuleAddsToItself_CountsWhatItAdds(string addition)
    {
        var before = Of(("package.json", "{}"), ("index.d.ts", "export * from './d/t';"), ("d/t.d.ts", "export interface Options { kept: 1; moved: 1; lost: 1 }"));
        var after = Of(
            ("package.json", "{}"),
            ("index.d.ts", $"import './more'; export * from './d/t'; {(addition.Contains("'test'", StringComparison.Ordinal) ? "export interface Options { kept: 1 }" : "")}"),
            ("d/t.d.ts", "export interface Options { kept: 1 }"),
            ("more.d.ts", $"export {{}}; {addition}"));

        var found = await CompareAsync(before, after);

        await Assert.That(found.NotCompared).IsEmpty();
        await Assert.That(Lines(found)).IsEquivalentTo(["Options: lost (d/t.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_NoSemicolons_StillReadsEveryStatementAndMember()
    {
        const string before = """
            export type Mode =
              | 'a'
              | 'b'
            export type Picked<T> = T extends string
              ? 'x'
              : 'y'
            export interface Options {
              first: string
              second?:
                | 'x'
                | 'y'
              run(
                input: string
              ): { nested: string }
              (call: string): void
              readonly [Symbol.iterator]: () => void
              get: string
              lost: Array<{ inner: string }>
            }
            export declare const gone: `a${string}b`
            export declare function kept(): void
            """;

        var found = await CompareAsync(Types(before), Types("""
            export type Mode = 'a'
            export type Picked<T> = T
            export interface Options { first: string, second: string, run: () => void, get: string }
            export declare function kept(): void
            """));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: gone (index.d.ts)", "Options: lost (index.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_Namespaces_AreComparedLikeTypes()
    {
        var before = Of(
            ("package.json", """{"types":"types/index.d.ts"}"""),
            ("types/index.d.ts", """
                /// <reference path="./charges.d.ts" />
                declare module 'test' { export class Client { static Kept: string } export namespace Client { interface Gone {} interface Kept { id: string } } export default Client; }
                """),
            ("types/charges.d.ts", "declare module 'test' { namespace Client { interface Charge { amount: number; fee: number } } }"));
        var after = Of(
            ("package.json", """{"types":"types/index.d.ts"}"""),
            ("types/index.d.ts", """
                declare module 'test' { export class Client { static Kept: string } export namespace Client { interface Kept { id: string } interface Charge { amount: number } } export default Client; }
                """));

        await Assert.That(Lines(await CompareAsync(before, after))).IsEquivalentTo(
            ["Client: Gone (types/index.d.ts)", "Client.Charge: fee (types/charges.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_ExportAssignment_ComparesTheNamespaceBehindIt()
    {
        var found = await CompareAsync(
            Types("declare function e(): e.App; declare namespace e { interface App { listen(): void; del(): void } var query: string; } export = e;"),
            Types("declare function e(): e.App; declare namespace e { interface App { listen(): void } } export = e;"));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: query (index.d.ts)", "App: del (index.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_ExportListInOneBlockOfANamespace_HidesNothingInTheOthers()
    {
        var after = Types("export namespace N { const a: 1; } export namespace N { const b: 1; const hidden: 1; export { b }; }");

        var found = await CompareAsync(Types("export namespace N { const a: 1; const b: 1; const hidden: 1; }"), after);

        await Assert.That(Lines(found)).IsEmpty().Because("a name that is only no longer exported by accident is not one users were given");
    }

    [Test]
    public async Task CompareAsync_MemberLostFromABaseType_IsListedOnceForTheTypeThatHadIt()
    {
        const string derived = "export declare class B extends A { static own: 1 } export declare class C extends Hidden {} export {};";

        var found = await CompareAsync(
            Types($"export declare class A {{ gone(): void; old: 1 }} declare class Hidden {{ lost(): void }} {derived}"),
            Types($"export declare class A {{ /** @deprecated */ old: 1 }} declare class Hidden {{ }} {derived}"));

        await Assert.That(Lines(found)).IsEquivalentTo(["A: gone (index.d.ts)", "C: lost (index.d.ts)"]);
        await Assert.That(found.Obsoleted).IsEquivalentTo(["A: now deprecated: old."]);
    }

    [Test]
    public async Task CompareAsync_NewlyDeprecated_IsOneLinePerTypeAndMessage()
    {
        var found = await CompareAsync(
            Types("""
                export declare const a: 1; export declare const b: 1; /** @deprecated */ export declare const old: 1;
                export interface Options { one: string; two: string; three: string }
                export declare function f(x: string): void; export declare function f(x: number): void;
                """),
            Types("""
                /** @deprecated Use {@link c} instead.
                 * It is faster.
                 * @see c */
                export declare const a: 1;
                /** Text.
                 * @deprecated Use {@link c} instead. It is faster. */
                export declare const b: 1; /** @deprecated */ export declare const old: 1;
                export interface Options { /** @deprecated */ one: string; /** @deprecated Gone in 3. */ two: string; three: string }
                /** @deprecated */ export declare function f(x: string): void; export declare function f(x: number): void;
                """));

        await Assert.That(found.Removed).IsEmpty();
        await Assert.That(found.Obsoleted).IsEquivalentTo(
        [
            "test: now deprecated: a, b. Use c instead. It is faster.",
            "Options: now deprecated: one.",
            "Options: now deprecated: two. Gone in 3.",
        ]);
    }

    [Test]
    public async Task CompareAsync_DeprecatedInternalMember_IsLeftOut()
    {
        var found = await CompareAsync(
            Types("export interface A { /** @internal */ x: 1 }"),
            Types("""
                export interface A {
                  /** @internal
                   * @deprecated no */
                  x: 1
                }
                """));

        await Assert.That(found.Obsoleted).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_TagInsideADocExample_IsNotATag()
    {
        const string example = """
            /**
             * Runs.
             * @example
             * run(); // see @internal
             */
            """;

        var found = await CompareAsync(Types($"{example}\nexport declare const gone: 1;"), Types(Two));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: gone (index.d.ts)"]);
    }

    private static IEnumerable<string> Lines(PublicApiComparison found) =>
        found.Removed.Select(r => $"{r.Type}: {(r.IsWholeType ? "all" : string.Join(", ", r.Members))} ({r.File})");
}
