# Commands

`ody --help` and `ody <command> --help` always match the version you have installed.

| Command | What it does |
|---|---|
| [`discover`](#discover) | Find the dependencies in the repository's manifests. |
| [`scan`](#scan) (alias `check`) | Check tracked integrations for new versions and write change reports. |
| [`track` / `untrack`](#track--untrack) | Start or stop checking integrations. |
| [`manage`](#manage) | Review integrations and choose which to track. |
| [`report list` / `report show`](#report) | List and read change reports. |
| [`handoff`](#handoff) | Put the open reports into one document for a coding agent. |
| [`search` / `details`](#search--details) | Look up packages in a registry. |
| [`trust`](#trust) | Choose the hosts allowed to receive registry credentials. |
| [`skills install`](#skills-install) | Write guides for coding agents into the repository. |

Bare `ody` opens the interactive shell. See [the quickstart](quickstart.md#use-the-interactive-shell).

## Options every command takes

| Option | What it does |
|---|---|
| `--json` | Print one line of JSON on stdout instead of text. |
| `--json-pretty` | Print indented JSON. Implies `--json`. |
| `--no-color` | Print without color. Setting `NO_COLOR` does the same. |
| `-v`, `--verbose` | Log in more detail, and print the log on stderr too. |
| `-h`, `-?`, `--help` | Show help. |

Each run writes its log to `.ody/logs/ody-<command>-<date>-<time>.log`, or to `~/.ody/logs/` outside a
repository or when `.ody` or `.ody/logs` is a link. ody keeps the last 10, and only you can read them. When a run
logs a warning or an error, its last line on stderr says how many and where the log is:
`3 warnings → .ody/logs/ody-scan-20261215-101500.log`.

On a terminal, text output colors the words that matter, such as a severity or a warning, with the terminal's
own 16 colors. Each stream decides alone: `ody scan > out.txt` keeps color on the progress and writes plain
text to the file. Piped output, `--json`, `--no-color` and `NO_COLOR` are never colored.

`report show` and `handoff` write Markdown. On a terminal with color on they print it styled for reading:
headings and labels bold, commands and links in cyan, severities and advisory IDs in their colors, and no
`#`, `**`, backticks or backslashes of ody's own. Text from release notes gets no style, and the notes in
`report show --full` stay as written. Piped, with
`--json` or with color off, you get the Markdown itself, which is what a coding agent reads.

## Options for choosing integrations

The commands that work on a repository take:

| Option | What it does |
|---|---|
| `-p`, `--path <path>` | The repository root. Defaults to the current directory. |
| `-e`, `--ecosystem <ecosystem>` | Only this ecosystem: `nuget` or `npm`. Repeatable. |
| `-i`, `-n`, `--identifier`, `--name <glob>` | Only integrations whose identifier matches the glob. `*` and `?` work, case is ignored. Repeat it (`-i a -i b`) to match any of several. |

`--path` works with `discover`, `scan`, `track`, `untrack`, `manage`, `report list`, `report show`,
`handoff` and `skills install`. `--ecosystem` and `--identifier` work with all of those except
`report list` and `skills install`.

The identifier is the npm package name with its scope (`lodash`, `@angular/core`) or the NuGet package ID
(`FluentValidation`). Quote a glob so your shell does not expand it: `-i "Microsoft.*"`.

## discover

```bash
ody discover [-p <path>] [-e <ecosystem>] [-i <glob>] [--prune | --untrack-absent]
```

Reads the manifests and lock files, records the integrations in `.ody/ody.db` and prints the tracking
review. New integrations are tracked. In [the interactive shell](quickstart.md#use-the-interactive-shell)
you can change that in the review before it is saved.

- `-e` and `-i` limit the run. Only matching integrations change.
- An integration that was found before but is gone now stays tracked, and `discover` warns about it. Pass
  one of these to handle it:
  - `--untrack-absent` keeps it but stops scanning it.
  - `--prune` deletes it. Within the `-e` and `-i` limits only, but check them first: a wrong limit
    deletes more than you meant.

## scan

```bash
ody scan [-p <path>] [-e <ecosystem>] [-i <glob>] [--no-enrichment] [--allow-credential-host <host>]
```

Checks each tracked integration for new versions and writes one change report per upgrade.
Scanning again is cheap: ody skips versions it has already seen.

First, `scan` looks up the release-note and changelog sources of each integration not looked up yet, several
at once, and prints `ody scan: finding changelog sources [23/144]` as each lookup ends. A first scan of a large project
spends most of its time here. A lookup that fails is retried on the next scan. One that finds nothing is tried
again a week later, or sooner once `discover` sees a new version. For some packages ody has its own
[list of repositories and web pages](https://github.com/odyscan/ody/blob/main/CONTRIBUTING.md#add-a-known-source-of-release-notes),
and a scan looks again when a new ody lists another one. When a host rate-limits these lookups, `scan` sends it no
more in that run and names it; the packages it held back are looked up on the next scan.

The summary table lists the integrations that need action, worst first: a failed scan, a security
advisory, a known breaking change, or a version its registry removed. The rest are counted: the other
upgrades, the frozen integrations with an upgrade held back, those with a notice on their current version,
and those up to date. `ody report list` shows every open report, and `scan --json` lists every integration.

A scan that can read release notes, migration guides or package files that an earlier one could not, such as after a rate limit,
updates the open report and prints how many it updated (`summary.reportsUpdated` in `--json`). A newly published
advisory is added to the open report and counted the same way. A compare link found later is added without being
counted. Held-back reports of frozen packages are updated too, but not counted.

When projects declare a package at different versions, `scan` looks for upgrades from one of them and checks every
declared version for security advisories. An advisory on another declared version gets its own report, which names the
files that declare it. `transitive` in `scan --json` counts these versions together with the transitive packages.

A minimum version, such as NuGet's `13.0.1`, is skipped when a lock file in the project's folder resolves the package,
since the lock file says which version runs. A version in `Directory.Packages.props` is skipped when every project that
uses the package has such a lock file. An exact version, such as `[13.0.1]` or npm's `1.2.5`, is always checked, even
when `overrides` in `package.json` replaces it.

- `--no-enrichment` skips the security advisory checks, for direct and transitive packages, and does not look
  online for missing release-note sources, migration guides, compare links or public API changes. Release-note
  sources found earlier are still used. Leave it off when you need advisories.
- `--allow-credential-host <host>` lets a host receive the registry credentials set in the scanned
  repository, for this run. Repeatable. See [security](security.md#granting-trust).

With no `.ody/` folder, `scan` prints a hint to run `ody discover` and exits 0.

## track / untrack

```bash
ody track   [-p <path>] [-e <ecosystem>] [-i <glob>]
ody untrack [-p <path>] [-e <ecosystem>] [-i <glob>]
```

Start or stop checking integrations, without a discovery run. Untracked integrations stay in the store, but
scans skip them. Pass `-e` or `-i`. `-i "*"` changes every integration.

## manage

```bash
ody manage [-p <path>] [-e <ecosystem>] [-i <glob>]
```

Shows the tracking review of what is already in the store. In the interactive shell you can change which
integrations are tracked. Outside it, `manage` only prints the review.

## report

```bash
ody report list [-p <path>] [-a | --all]
ody report show <ecosystem:name> [-p <path>] [--full]
ody report show -i <glob> [-p <path>] [-e <ecosystem>] [--full]
```

`report list` shows the open reports, the most severe first and then the newest. A report on the version you
run now, such as an advisory on a transitive package, has no upgrade, so its To column shows `—`. `--all`
adds the reports hidden because their integration is frozen (see
[the quickstart](quickstart.md#why-is-the-list-empty)) and a Status column that marks them `suppressed`.

`report show` prints a digest of the open reports for the matching integrations: the advisories, the
maintainers' migration guide for each major the upgrade crosses, then the breaking changes, deprecations
and compatibility notes, each with the version that brought it, newest first. A digest stays near one
screen, so it counts what it leaves out and gives the command for the rest. Breaking changes come from the release notes
and from comparing the two versions in the registry: removed import paths, and, in a major upgrade (from 0.4 to 0.5 counts
as one), a higher Node minimum, dropped peer majors and dropped .NET target frameworks. For a major upgrade of a NuGet
package, ody also downloads both versions and lists the types and members that are gone, up to 20 types, and what is newly
marked `[Obsolete]`. The packages' code is never run. `Compare:` at the top links the GitHub page
with every commit between the two versions, when the repository has both.
`--full` prints every version with its release notes instead, under the same advisories and migration guides.
Name the package as `npm:aws-sdk`, as a bare name for every ecosystem, or with `-i` and `-e`; the name may be a glob.

## handoff

```bash
ody handoff [-p <path>] [-e <ecosystem>] [-i <glob>] [-a | --all]
```

Puts the open reports into one short Markdown index for a coding agent, most urgent first: per report, the
versions, the severity, one line of why it matters and the `ody report show` command for its digest. The
migration guides come first, each one once with the packages it applies to. The index stays near 4k tokens;
past that, upgrades with no advisory and no breaking change are named in one closing line, unless the name is
unsafe to paste. Without `-e` or `-i` it covers every integration. `--all` adds the reports hidden because
their integration is frozen. An entry whose package name or `--path` is not safe to paste into a shell has no command, and
its `show` in `--json` is null. See [use ody with coding agents](agents.md#hand-off-the-reports).

## search / details

```bash
ody search npm <query>     [-t | --take <n>] [-r | --registry <url>]
ody search nuget <query>   [-t | --take <n>] [-r | --registry <url>]
ody details npm <package>   [-r | --registry <url>]
ody details nuget <package> [-r | --registry <url>]
```

Look up packages without a repository. `search` lists the packages that match the query, 20 by default.
`details` shows one package's versions, license and other data.

`--registry` picks another registry: the npm registry's base URL, or a NuGet feed's V3 service index URL.
The defaults are `https://registry.npmjs.org` and `https://api.nuget.org/v3/index.json`.

## trust

```bash
ody trust add <host>
ody trust list
ody trust remove <host>
```

Choose which hosts may receive the registry credentials set in a scanned repository. The list is per user,
in `~/.ody/trusted-hosts`. `trust list` also shows the hosts from `ODY_ALLOWED_CREDENTIAL_HOSTS`. See
[security](security.md#granting-trust).

## skills install

```bash
ody skills install [-p <path>] [--force]
```

Writes three guides for coding agents into `.agents/skills/`: `ody-discover`, `ody-scan` and `ody-apply`.
They cover the steps in the quickstart. A guide that is already there is kept unless you pass `--force`.
See [use ody with coding agents](agents.md).

## Exit codes

| Code | Meaning | `error.code` in JSON |
|---|---|---|
| 0 | Success | |
| 1 | Any other failure, or a mistyped option or command | `general-error`, or `invalid-usage` for the mistype |
| 2 | Wrong usage, such as `--prune` with `--untrack-absent`, or a `--path` folder that does not exist | `invalid-usage` |
| 3 | A file could not be read or written | `io-error` |
| 4 | A network request failed | `network-error` |
| 5 | Not found | `not-found` |

Some cases worth knowing:

- `scan` exits 1 when any integration failed to scan, or when it could not save the results for transitive
  packages. It still checks the rest and prints its full result.
- `scan` exits 0 when a credential was held back. See [security](security.md#the-trust-boundary) for why.
- `report show`, `details` and `trust remove` exit 5 when there is nothing to show or remove.

When a command fails, it prints the reason on stderr. With `--json` it also prints one object on stdout:

```json
{"command":"report show","error":{"code":"not-found","message":"no change report matches the given scope."}}
```

`command` is `ody` when no command matched. For an unexpected error the message holds only the error's
type; the full message is on stderr. A command that already printed its result, such as `scan`, keeps
stdout to that result, and only the exit code shows the failure.

The JSON each command prints on success is described in [use ody in CI](ci.md#read-the-json).
