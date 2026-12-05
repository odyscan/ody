---
name: ody-discover
description: Inventory NuGet and npm dependencies in a repository using the Odyssey CLI (`ody discover`). Use when the user asks to find, list, or take stock of the project's dependencies, or before scanning for upgrades.
---

# Odyssey — discover dependencies

`ody` is a local-first CLI that detects dependency changes for **NuGet** and **npm**. `discover`
builds the inventory every other command reads from. It is the first step of the
**discover → scan → remediate** loop.

## What it does

Walks the repository for ecosystem manifest files and persists the found
integrations into the local workspace database at `.ody/odyssey.db`.

| Ecosystem | Manifests read |
|---|---|
| NuGet | `.csproj`, `Directory.Packages.props`, `packages.config`, `packages.lock.json` |
| npm | `package.json`, `package-lock.json`, `yarn.lock`, `pnpm-lock.yaml` |

Lock files never add a tracked integration. They supply resolved versions, and every other package
they resolve is recorded as a **transitive package** for `scan` to vuln-check.

## Commands

```bash
# Inventory every dependency in the current repository
ody discover

# Operate on a different checkout
ody discover --path ../other-repo

# Scope to one ecosystem or a glob of package ids
ody discover --ecosystem nuget
ody discover --identifier "Microsoft.Extensions.*"

# Machine-readable, line-oriented JSON (one doc per line — pipe to jq -c)
ody discover --json
```

### Useful flags

| Flag | Effect |
|---|---|
| `-p`, `--path <dir>` | Repository root. Defaults to the current directory. |
| `--ecosystem <e>` | Scope to `nuget` / `npm`. Repeatable. |
| `--identifier <glob>` | Case-insensitive glob, e.g. `"Microsoft.*"`. |
| `--prune` | Delete integrations absent from this run (within scope). |
| `--untrack-absent` | Keep absent integrations but stop scanning them. Mutually exclusive with `--prune`. |
| `--no-enrichment` | Skip resolving enrichment sources (GitHub Releases, changelog, RSS). |
| `--json` / `--json-pretty` | Emit JSON. |
| `--verbose` / `-v` | Print engine diagnostics on stderr. Off by default. |

## Workflow

1. **Discover** the inventory (`ody discover`).
2. **Scan** for new versions and breaking changes (`ody scan`) — see the `ody-scan` skill.
3. **Remediate** from the brief `ody handoff` prepares — see the `ody-apply` skill.

> Run `discover` after manifests change (new dependency, version bump, dependency removed)
> so the inventory — and therefore the next scan — reflects reality. `scan` only sees what
> `discover` recorded.

## Notes

- `discover` is **safe and idempotent**: a plain run never deletes whole integrations.
- The interactive REPL launches with a bare `ody` (no subcommand).
