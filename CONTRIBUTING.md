# Contributing to ody

Thanks for helping. This page says what changes we take and how to get one merged. How the code itself is
written is in [`CODING_STANDARDS.md`](CODING_STANDARDS.md).

## Questions, bugs and ideas

- **A question** goes to [Discussions](https://github.com/odyscan/ody/discussions).
- **A bug** goes to an [issue](https://github.com/odyscan/ody/issues/new/choose). Include the command, what
  you expected, what you got, your OS and `ody --version`.
- **An idea for a feature** starts as an issue, so we can agree on it before anyone writes code.
- **A security problem** never goes in a public issue. See [`SECURITY.md`](SECURITY.md).

## What pull requests we take

- **Bug fixes and tests in `Odyssey.OpenCli`, and docs**: welcome. Open the PR directly.
- **New features, new commands or options, and new ecosystems**: open an issue first and wait until a
  maintainer agrees to it. A PR without one may be closed with a link back here.
- **Any change to the shared projects**: `Odyssey.Abstractions`, `Odyssey.ConsoleUi`, `Odyssey.NuGet`,
  `Odyssey.Npm`, `Odyssey.Orchestration`, `Odyssey.Reporting` and the `Odyssey.Tests.Common*` projects.
  Issue first, bug fixes included. Code outside this repo builds on these projects, so a change there
  needs more care than it looks.

Keep each PR to one change. A small PR gets reviewed sooner.

## Build and test

You need the .NET SDK named in [`global.json`](global.json), and Node.js 22 or later for the npm channel.

```bash
dotnet build Odyssey.OpenCli.slnx
dotnet test --solution Odyssey.OpenCli.slnx
npm test --prefix distribution/npm   # the npm channel
build/checks.sh                      # text checks the build cannot make
```

Every warning is an error, so a clean build is part of the check. Write the failing test first, then the
code that makes it pass.

## Commits

A push publishes every commit, not only the last, and CI audits each one on its own
(`build/audit-commits.sh`). Run the audit before you push:

```bash
build/audit-commits.sh --messages origin/main HEAD
```

- Messages follow [Conventional Commits](https://www.conventionalcommits.org): `type(scope): description`.
  Types: `feat`, `fix`, `refactor`, `perf`, `docs`, `test`, `chore`.
- Cite issues as `odyscan/ody#N`. A bare `#N` fails the audit.
- No secrets. The audit runs [gitleaks](https://github.com/gitleaks/gitleaks).
- No merge commits. To catch up with `main`, rebase and push with `--force-with-lease`.

## Pull requests

- CI must pass: build, tests and the commit audit.
- A maintainer reviews every PR. We merge by rebase, so each commit lands as you wrote it.
- Say in the description what changed and why, and link the issue.
- A change users will notice adds a line under `[Unreleased]` in [`CHANGELOG.md`](CHANGELOG.md).

## Releases

Maintainers only. Before pushing a `v<version>` tag, rename `[Unreleased]` in `CHANGELOG.md` to
`[<version>] - <date>`. The release workflow takes the release notes from that section and stops at once
if it is missing.

## Using AI tools

AI help is fine. [`AGENTS.md`](AGENTS.md) gives coding agents the same rules as this page. You are still
the author:

- You have run the build and the tests yourself.
- You can explain every line of the change, and you answer review comments yourself.
- The PR description is yours, short and specific.

We close PRs that look generated without care: large, unasked-for, or not tested.

## License

By contributing, you agree that your work is licensed under the [Apache License 2.0](LICENSE), the same
license as the rest of the project.
