---
name: ody-scan
description: Detect new versions and breaking-change/vulnerability reports for NuGet and npm dependencies using ody (`ody scan`). Use when the user asks to check for outdated dependencies, find upgrades, review dependency changes, or read a change report.
---

# ody — scan for dependency changes

`ody` is a local-first CLI that detects dependency changes for **NuGet** and **npm**. `scan`
reads the inventory that `discover` built, queries the public registries for newer versions,
and records one **change report per detected upgrade** in the workspace database (`.ody/ody.db`).

This is step two of the **discover → scan → remediate** loop.

## What it does

- Reads the inventory from `.ody/ody.db` (run `ody discover` first).
- Detects new versions per tracked integration.
- Is **incremental**: per-integration scan cursors mean a second run does not re-report
  the same change.
- Records one change report per integration (`from` = current baseline, `to` = newest version);
  a later scan that finds a newer version replaces it.
- **Prunes** reports for upgrades that have already been adopted (the integration's
  baseline moved past the report's `from` version) — non-fatally.
- Checks every **transitive package** — a version the lock files resolve that no manifest declares —
  for security advisories, and records a **transitive report** for each vulnerable one (`report list`
  marks it `(transitive)`). Transitive packages are never tracked and never get upgrade reports.
- Checks every **other declared version** too, when projects declare one package at different versions. A
  vulnerable one gets its own report, which names the manifests that declare it.
- Says what it could **not** check: an ecosystem with no lock file (most .NET repositories — set
  `RestorePackagesWithLockFile` to write `packages.lock.json`), a package on a private feed (never sent
  to OSV), or an advisory lookup that failed. None of these means clean.

## Commands

```bash
# Scan the whole inventory in the current repository
ody scan

# Alias
ody check

# Scope to one ecosystem or a glob of package ids
ody scan --ecosystem npm
ody scan --identifier "Microsoft.Extensions.*"

# Machine-readable JSON
ody scan --json
```

### Useful flags

| Flag | Effect |
|---|---|
| `-p`, `--path <dir>` | Repository root whose `.ody/ody.db` to scan. |
| `--ecosystem <e>` | Scope to `nuget` / `npm`. Repeatable. |
| `--identifier <glob>` | Case-insensitive glob, e.g. `"Microsoft.*"`. |
| `--no-enrichment` | Skip the security advisory checks, and do not look online for missing release-note sources, migration guides, compare links or public API changes. Leave it off when you need advisories. |
| `--json` / `--json-pretty` | Emit JSON. |
| `--verbose` / `-v` | Print engine diagnostics on stderr. Off by default. |

## Reading reports

```bash
# List the open change reports
ody report list

# Include reports that were suppressed (frozen)
ody report list --all

# One integration's report(s) as a digest: advisories, the migration guide of each major crossed (read it first),
# then breaking changes and deprecations, each with its version
ody report show nuget:FluentValidation

# The same, as JSON: one entry per report with its row fields plus a `digest` field
ody report show nuget:FluentValidation --json

# Every version and its release notes, only when the digest is not enough
ody report show nuget:FluentValidation --full

# For an agent brief over a scope (an index, most urgent first), run `ody handoff` — see the `ody-apply` skill
ody handoff -e nuget
```

Each report carries the **ecosystem**, **package**, **from → to** version transition,
**severity**, and enrichment (release notes / changelog) so an agent can act on it directly. Reports
are not files: read them through the CLI, never from `.ody/`.

## GitHub release notes need a token above 60 requests an hour

Enrichment reads the GitHub Releases API, which allows an anonymous caller 60 requests an hour. One
scan of a mid-sized repository spends that, and every scan after it in the hour records **empty
release notes** — a report that looks clean and is not. There is no flag: `ody scan` reads
`GITHUB_TOKEN`, then `GH_TOKEN`, from the environment, and failing both asks the `gh` CLI
(`gh auth token --hostname github.com`), so `gh auth login` is setup enough. It sends the token only to GitHub's own hosts,
and never writes it anywhere.

A run that hit the cap says so in its warnings — `rate-limited an anonymous request`. Treat that as
"enrichment is missing", not "this release has no notes".

A report says why a version has no notes — `No release notes. github-releases: rate-limited` — and
`--json` rolls up every source the scan stopped asking in `parkedSources`, always present:

```jsonc
"parkedSources": [
  {
    "sourceType": "github-releases",
    "reason": "rate-limited",             // or failing
    "integrations": 31,
    "versionsWithoutNotes": 214,
    "remedy": "set GITHUB_TOKEN (or GH_TOKEN), or sign in with gh, to raise the limit"  // null when none
  }
]
```

Those versions keep empty notes; a later scan does not revisit them.

`notesGaps`, also always present, counts every version left without notes by reason, whatever the cause.
`reason` is display text, not a fixed code:

```jsonc
"notesGaps": [
  {
    "reason": "github-releases: returned nothing",
    "versions": 405,
    "largest": [ { "identifier": "typescript", "versions": 391 }, { "identifier": "rxjs", "versions": 14 } ],
    "otherPackages": 0
  }
]
```

## Withheld credentials — green does not always mean complete

A scan never sends a registry credential to a host that only the scanned repository's own config names.
When that happens the feed is polled **anonymously**, so it returns only its public subset: the run exits
`0` and the rows read as clean while covering less than they claim. **Do not treat exit `0` alone as a
complete scan.**

Check `credentialDenials` in the JSON envelope — always present, empty when nothing was withheld:

```jsonc
{
  "results": [ { "identifier": "Acme.Widgets", "credentialWithheld": true } ],
  "credentialDenials": [
    {
      "host": "feed.test",
      "configFile": "/repo/nuget.config",
      "reason": "untrusted_host",          // or insecure_scheme / unsupported_scheme
      "description": "the host is named only by configuration inside the scanned repository",
      "remedy": "ody trust add feed.test, then re-run the scan",
      "identifiers": ["Acme.Widgets"]
    }
  ],
  "summary": { "credentialDenied": 1 }
}
```

`remedy` already names the exact entry each reason needs — a bare host for `untrusted_host`, the
`http://` form for `insecure_scheme`, and no entry at all for `unsupported_scheme`, which needs the feed
pointed at an https URL instead. Prefer it over composing a command yourself.

Granting trust is a per-user decision, so it is never taken automatically — surface the remedy and let a
human run it:

```bash
ody trust list                    # what the next scan will trust, and what it will ignore
ody trust add feed.test           # allow a host
ody trust add http://nexus.corp   # allow it over http:// too (the credential goes unencrypted)
ody trust remove feed.test        # stop allowing a host
```

`ody trust` manages host **names** only; ody never stores a credential. Entries `trust list` marks
`ignored` are present in the file or environment variable but rejected by the grammar
(`[http://]host[:port]` — no path, no credentials, no wildcards), so a scan silently skips them.

## Workflow

1. **Discover** the inventory (`ody discover`) — see the `ody-discover` skill.
2. **Scan** for changes (`ody scan`) — this skill.
3. **Remediate** from the brief `ody handoff` prepares — see the `ody-apply` skill.

> `scan` only inspects integrations `discover` recorded and that are still tracked.
> If a package is missing from the results, run `ody discover` first.
