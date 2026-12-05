---
name: ody-apply
description: Remediate the dependency upgrades surfaced by Odyssey change reports (NuGet/npm). Use when the user asks to apply, fix, upgrade, bump, or resolve a dependency change report, or to open a PR that adopts a newer dependency version.
---

# Odyssey — remediate a dependency change

`ody` is a local-first CLI that detects dependency changes for **NuGet** and **npm**. This skill
drives **remediation**: turning the change reports produced by `ody scan` into merged upgrades.

> **There is no `ody apply` command.** The CLI prepares the brief (`ody handoff`); the coding
> agent applies it (edit, verify, open a PR). After the PR merges, the inventory **self-heals** —
> see step 4.

## Prerequisites

Open change reports exist. If `ody handoff` says `Nothing to hand off.`, run the loop first:

```bash
ody discover        # build the inventory (see ody-discover skill)
ody scan            # record change reports (see ody-scan skill)
```

## Remediation workflow

1. **Get the brief.**
   ```bash
   ody handoff                                  # every open report, one Markdown document
   ody handoff -e nuget                         # one ecosystem
   ody handoff -e nuget -i FluentValidation     # one integration (identifier is a case-insensitive glob)
   ody handoff --all                            # fold in reports suppressed because their integration is frozen
   ody handoff --json                           # the same rows as `ody report list --json`, plus a `markdown` field per report
   ```
   In `--json` the rows carry the same fields as `ody report list --json`, but in the handoff's own
   order (most urgent first, not newest first), and each `markdown` field is a standalone report
   starting at `#` — the text document demotes the same reports to `##` under its own title.
   The document opens with a title and a short preamble, then one section per report, most urgent
   first: reports carrying a **security advisory** lead (highest CVSS band first), then the rest by
   change severity. Each section carries the **package**, the **from → to** transition, the
   **severity**, the **Declared in** manifest paths, and whatever enrichment the scan captured
   (release notes, breaking changes, migration steps). Work top-down.

2. **Adopt the target version** the way the manifest declares it.
   - NuGet: edit the `PackageReference Version` (or `Directory.Packages.props` central version).
   - npm: edit `package.json`, then run `npm install` (or `npm ci`) to refresh the lockfile.
   Use the report's **to** version as the target. One package per branch and PR so each change is reviewable.

   A **transitive** report (marked `(transitive)`, with **Resolved in** lock files instead of
   **Declared in**) is on a package no manifest declares. Follow its **How to fix** section in order:
   re-resolve the lock, else pin the fixed version with the package manager's override, else upgrade the
   dependency that pulls it in. The fixed version is in the advisory.

3. **Verify the upgrade** before opening the PR — the report's breaking-change notes tell you where
   the risk is.
   - Restore/build: `dotnet build` / `npm run build`.
   - Run the test suite: `dotnet test` / `npm test`.
   - If the report flagged a breaking change, search the codebase for the affected APIs/usages and adapt.

4. **Commit and open a PR.** (You, the agent, own branch / commit / push / PR.) Quote the report's
   package and **from → to** transition so reviewers can trace the change.

5. **After merge — let it self-heal.** There is no "mark applied" step. Once the manifest carries the
   new version:
   ```bash
   ody discover        # current_version advances to the adopted version
   ody scan            # re-baselines and retires the now-adopted report
   ```
   This post-merge refresh is normally run by **CI on `main`** (`ody discover && ody scan`), not by hand.

## Rules of thumb

- **One dependency per PR.** Keeps the change and its verification scoped.
- **Trust the brief, but confirm.** It identifies *what* moved; verify the build/tests still pass.
- **`handoff` changes nothing.** Run it as often as you like; only `discover` and `scan` move state.
- **Never edit `.ody/`** — `scan` owns the reports (and retires adopted ones).
- If an upgrade is unwanted, suppress the report via `ody manage` rather than editing anything.
