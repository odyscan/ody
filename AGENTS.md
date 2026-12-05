# AGENTS.md

`ody` finds changes in a repository's NuGet and npm dependencies and writes one markdown change report per
upgrade. [`README.md`](README.md) covers what it does and how to use it.

- **Before writing, changing or reviewing code**, read [`CODING_STANDARDS.md`](CODING_STANDARDS.md). It
  holds every coding and test rule; the list under Code below is only the short form.
- **Before opening a PR**, read [`CONTRIBUTING.md`](CONTRIBUTING.md): which changes need an agreed issue
  first, and what the PR must pass.

## Build and test

```bash
dotnet build Odyssey.OpenCli.slnx
dotnet test --solution Odyssey.OpenCli.slnx
npm test --prefix distribution/npm   # the npm channel
build/checks.sh                      # text checks the build cannot make
```

Every warning is an error. The analyzer settings are in `.editorconfig`, `Sonar.globalconfig` and `SonarLint.xml`.

## Code

- Test first: a failing test, then the simplest code that passes, then refactor.
- No `//` or `/* */` comments in C#. Say the why in a name, a guard clause or a test's `.Because(...)`. Tool
  directives (`#pragma` with its reason) and the markers architecture tests read stay.
  `CommentRatchetTests` counts what is left in `tests/Odyssey.OpenCli.Tests/Architecture/Baselines/`, and a
  count may only go down.
- An XML doc summary that restates the name or signature is deleted. A doc block is at most 6 lines.
- `internal` by default. A type is `public` only when another project uses it.
- No project reference outside this repo.

## Commits

A push publishes every commit, not only the last, and CI audits each one on its own (`build/audit-commits.sh`).

- [Conventional Commits](https://www.conventionalcommits.org): `type(scope): description`.
- Cite issues as `odyscan/ody#N`. A bare `#N` or an ADR number fails the audit.
- Commit with your GitHub noreply email.
- No merge commits. PRs rebase-merge, so each commit lands as it was audited.
- No secrets: the audit runs gitleaks (`pacman -S gitleaks`, or its GitHub release).

Run the audit before you push: `build/audit-commits.sh --messages origin/main HEAD`.
