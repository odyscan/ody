# Coding Standards

How code is written in this repo. [`CONTRIBUTING.md`](CONTRIBUTING.md) covers how a change gets in.

Rules a tool can check fail the build: the analyzers (`.editorconfig`, `Sonar.globalconfig`, the limits in
`SonarLint.xml`) and the architecture tests in `tests/Odyssey.OpenCli.Tests/Architecture/`. Every warning
is an error. Review checks the rest.

## General

- **Simplest viable code**: the least code that solves the problem without hurting maintainability or
  performance.
- **Plain language**: short common words, short sentences. This covers XML docs and all user-facing text:
  log and exception messages, CLI help and output, and the READMEs.
- **Refactor PRs keep behavior.** Test assertions do not change; tests may be renamed, moved or
  re-arranged. Where coverage is thin, add tests that pin today's behavior in a first commit. A behavior
  change is its own `fix` or `feat` PR.

## Comments

- **No `//` or `/* */` comments in C#.** Say the why in a name, a guard clause, or a test's
  `.Because(...)`. `CommentRatchetTests` counts what is left per file in
  `tests/Odyssey.OpenCli.Tests/Architecture/Baselines/comments.txt`, and a count may only go down.
- **Always kept**: tool directives (`#pragma` with its reason, ReSharper and `lang=` hints) and the
  one-line markers in `CommentRatchetTests.Markers`, each with its reason: `size:`, `types:`, `copy:`,
  `ecosystem-literal:` and `ponytail:`.
- **XML docs are optional.** A member that has one has a `<summary>`, plus the `<param>`/`<returns>` tags
  that complete it. The summary says what the name and signature don't.
  - A summary that restates the name or signature is deleted. One that fits in a 120-character line is one
    line: `/// <summary>...</summary>`.
  - A doc block is at most 6 lines. `CommentRatchetTests` lists the longer ones in `Baselines/xml-docs.txt`,
    and a count may only go down. A block that must stay long for security starts its remarks with
    `/// <remarks>security: <reason>`.
  - At most three examples in `<remarks>`, picked for the edge cases. A full table lives in a test.
  - An implementation of a documented member has a bare `<inheritdoc />`, never a copy of its text.
  - `<exception>` is only for an exception a caller is meant to catch.
- **No issue numbers in code.** The code states the reason itself.

## Size and complexity

| Limit | Production | Tests |
|---|---|---|
| File length (lines) | 300 needs a reason, 500 is too long | 500 needs a reason, 800 is too long |
| Method length (lines) | 30 needs a reason, 60 fails | 50 needs a reason, 100 fails |
| Cognitive complexity per method | 10 needs a reason, 15 fails | 15 needs a reason, 25 fails |
| Parameters (methods and DI constructors) | 5 needs a reason, 7 fails | 5 needs a reason, 7 fails |

- **Past the first number**, split the code, or keep it whole with a `[SuppressMessage]` whose
  `Justification` says why.
- **Past the second number**, the build fails: a method with 7 parameters builds, one with 8 fails.
- **A file that is long by nature**, usually a bundle of wire DTOs for one external API, opts out of the
  file-length limit with a marker line that gives the reason: `// size: wire DTOs for the GitHub releases API`.

## Code shape

- **`internal` by default.** A type is `public` only when another project uses it.
- **`sealed` by default**, records included. A class stays unsealed only when sealing it would change
  something, such as a class a test wraps in `Substitute.ForPartsOf`.
- **One top-level type per file**, named after the type. A bundle of wire DTOs for one external API is the
  exception, marked `// types: <reason>`.
- **Primary constructors** for DI; positional records: `public record Foo(Guid Id, string Name);`
- **Braces** on every statement that spans more than one line. **`var`** when the type is clear from the
  right-hand side.
- **`using` directives** for every type, no fully qualified names inline, no unused `using`s.
- **Non-nullable strings**: when `null` and `""` mean the same thing, declare `string` and start at
  `string.Empty`. Use `string?` only when null has its own meaning.
- **Extension members only in `extension(...)` blocks**, in a `*Extensions` class. No `*Helpers` or
  `*Utils` grab-bag classes.
- **Namespaces match the project and the folder.** Moved code gets its namespace renamed too.
- **No project reference outside this repo.**

## Functional style

- **Stateless logic is a pure function**: a `static` method or an `extension(...)` member, with no I/O and
  no hidden state. I/O happens at the edges: commands, stores and HTTP clients.
- **Data passed between steps is immutable**: records, `init` properties, `with` expressions.
- **`switch` expressions and pattern matching** over `if`/`else` ladders. **LINQ for transforms**;
  `foreach` for side effects or when a loop needs `await`.
- **No Result/Either library and no `Map`/`Bind` chains.**
- **Exceptions never steer flow inside a class.**

## Closed sets

- **A value the code compares or switches on is an enum**, or a sealed record with static instances when
  each value carries data. Strings exist only at the edges: the wire, files and config.
- **No `"nuget"`/`"npm"` literals outside the ecosystem projects.** Use the ecosystem's `*Ecosystem`
  class. An edge that must spell the word marks its line `// ecosystem-literal: <reason>`.
- **An identity made of several values is a value type** that normalizes its parts in its constructor, so
  two spellings of the same thing compare equal.

## Interfaces and DI

- **An interface needs a reason**: two or more implementations, a fake that a test needs, or an extension
  point that a host outside this repo fills in.
- **No optional `= null` constructor dependencies.**
- **Test-only types live in test projects.**

## Logging and telemetry

- **Call `logger.LogX(...)` directly.** Use `[LoggerMessage]` only on hot paths, such as per package or per
  version in a scan.
- **Every `catch` logs** before it returns a fallback. Where a log would only be noise, make it a `Try*`
  method instead.
- **A catch that already shows the error to the user logs at Information**, so the log shows only under
  `--verbose` and the user does not see the error twice.
- **The logger category is the full type name of the class that logs**: `ILogger<T>`, or
  `loggerFactory.CreateLogger(typeof(X))` in a static class.
- **One `ActivitySource` and one `Meter` per project**, named after the project in its `<Project>Telemetry`
  class.
- **Every failing exit code goes through the shared failure call**, so `--json` always gets its error
  object. `FailureCallArchitectureTests` lists the few exceptions.

## Tests

Tests meet the same rules as production code, one notch lower where a limit has a number.

- **TUnit** with its own assertions: `await Assert.That(actual).IsEqualTo(expected)`.
- **Naming**: `Method_Scenario_Outcome`, or `Method_Outcome` when there is no condition.
- **Hand-written fakes first**; NSubstitute only when a manual fake would be too much. One copy of each
  fake, in `Odyssey.Tests.Common`.
- **Every test asserts something real.** Test each behavior once, at the highest public seam. Variants are
  `[Arguments]` rows on one test.
- **A test that can't run here calls `Skip.Test(reason)`**, never returns early.
- **`[NotInParallel]` keys go on the class.** TUnit honours one key per test.
- **Metrics**: capture with `MeterOutcomeCapture.OnThisFlow`, which keeps only what the test's own async
  flow recorded.
- **No test opens a real socket to a third party.** Fake the HTTP handler. A live call goes red when
  nothing is wrong and slows down when the far side rate-limits.
