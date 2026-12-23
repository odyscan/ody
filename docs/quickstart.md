# Quickstart

From a fresh install to your first change report. [Install ody](install.md) first.

Each step below is one command. To run them in one session instead, type bare `ody` and drop the `ody`
prefix: see [use the interactive shell](#use-the-interactive-shell).

```mermaid
flowchart LR
    discover["ody discover"] --> scan["ody scan"]
    scan --> list["ody report list"]
    list --> show["ody report show"]
    show --> handoff["ody handoff"]
    handoff --> upgrade["You or an agent upgrade"]
    upgrade -->|scan again| scan
```

## Find the dependencies

```bash
cd /path/to/your/repo
ody discover
```

`ody discover` reads the repository's manifests and lock files, such as `package.json` and `.csproj`
files, and lists every NuGet and npm package it finds. [Reference](reference.md#what-ody-reads) lists
every file it reads. ody calls each package it tracks an *integration*.

![ody discover finds three npm packages in package.json and tracks all of them](assets/ody-discover.png)

Every new integration is tracked. To choose which ones to track, run `ody manage`
in [the interactive shell](#use-the-interactive-shell), or use `ody untrack` (see [commands](commands.md#track--untrack)).

The first run creates `.ody/` in the repository root. Everything ody knows about the repository lives in
`.ody/ody.db`. ody puts a `.gitignore` in `.ody/`, so git leaves it out: the store belongs to your machine, not
to the repository.

## Scan

```bash
ody scan
```

`ody scan` asks the package registries for new versions of each tracked integration. For each upgrade it
finds, it gathers the release notes, changelog entries and security advisories, and writes a change report.
The log goes to `.ody/logs/`. Add `--verbose` to see each request in detail.

![ody scan checks three integrations, finds new versions of each and writes three reports](assets/ody-scan.png)

Release notes come from GitHub, which allows 60 requests an hour without a token. Sign in with `gh auth
login`, or set `GITHUB_TOKEN`, to raise that to 5,000. See [security](security.md#a-github-token-for-release-notes).

## Read the reports

```bash
ody report list
```

This lists the open reports, the most severe first.

![ody report list shows three Critical reports: express, commander and chalk, each with its from and to version](assets/ody-report-list.png)

Severity is one of:

| Severity | Meaning |
|---|---|
| Critical | At least one breaking change |
| High | A major version bump whose notes give migration steps, whose first release has no notes, or that has a migration guide naming the major (or whose guide or prerelease notes could not be read, such as offline) |
| Medium | A minor version bump, or a major one whose notes show no breaking change and that has no such guide |
| Low | A patch bump |

Below 1.0, a bump of the leftmost non-zero part (0.3 → 0.4, 0.0.3 → 0.0.4) counts as a major bump, since
it may break; its first release is `0.4.0` or `0.0.4`. A bump that stays on its line (0.3.1 → 0.3.2) is a
patch.

A security advisory raises a report to the advisory's own severity when that is worse. A report can also be
about the version you have now rather than an upgrade: it is Critical when the registry has removed that
version, and Medium when the registry delisted or deprecated it.

To read the reports for one integration:

```bash
ody report show npm:commander
```

A report shows the advisories, license changes, breaking changes and deprecations ody found between your
version and the newest, each with the version that brought it. Add `--full` for every version and its
release notes.

![The commander report on a terminal: severity, the 13.1.0 to 15.1.0 upgrade, then the breaking changes and deprecations with the version that brought each](assets/ody-report-show.png)

### Why is the list empty?

An integration pinned to one exact version, such as `"commander": "13.1.0"` in `package.json` or
`[13.1.0]` in a `.csproj`, is *frozen*: you chose that version on purpose. ody keeps its update reports
out of the list. It still shows them when the pinned version has a security advisory.
`ody report list --all` shows the hidden reports too.

## Act on the reports

```bash
ody handoff
```

`ody handoff` lists the open reports, most urgent first, in a short Markdown index that a coding agent can
work from. Each entry gives the `ody report show` command for that report. ody itself never edits your
repository.

After you upgrade, run `ody discover` and `ody scan` again. ody sees the new version and grades the next
upgrade from there.

`ody skills install` writes guides into `.agents/skills/` that teach a coding agent to run `discover` and
`scan` and to apply the upgrades. [Use ody with coding agents](agents.md) covers both.

## Use the interactive shell

```bash
ody
```

Bare `ody` opens an interactive shell. Type the same commands without the `ody` prefix, with completion and
highlighting. The status bar shows the version and the repository the shell works on.

![The ody interactive shell: the ody logo and version, then report list showing three Critical reports](assets/ody-shell.png)

In the shell, `discover` and `manage` let you pick what to track. The shell also has a few commands of its own:

| Command | What it does |
|---|---|
| `cd <path>` | Work on another repository |
| `history` | Show the commands entered this session |
| `clear`, `cls` | Clear the screen |
| `help`, `?` | List the commands |
| `exit`, `quit`, Ctrl-D | Leave the shell |

## Next

- [Commands](commands.md) for every option.
- [Use ody in CI](ci.md) to scan on every build.
- [Use ody with coding agents](agents.md) to let an agent apply the upgrades.
- [Security](security.md) before you scan a repository that uses a private feed.
