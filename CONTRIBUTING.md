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
- **Migration guides**: welcome. See [Add a migration guide](#add-a-migration-guide).
- **Sources of release notes ody does not find**: welcome. See
  [Add a known source of release notes](#add-a-known-source-of-release-notes).
- **New features, new commands or options, and new ecosystems**: open an issue first and wait until a
  maintainer agrees to it. A PR without one may be closed with a link back here.
- **Any change to the shared projects**: `Odyssey.Abstractions`, `Odyssey.ConsoleUi`, `Odyssey.NuGet`,
  `Odyssey.Npm`, `Odyssey.Orchestration`, `Odyssey.Reporting` and the `Odyssey.Tests.Common*` projects.
  Issue first, bug fixes included; the migration guide list and the known sources list are the exceptions.
  Code outside this repo builds on these projects, so a change there needs more care than it looks.

Keep each PR to one change. A small PR gets reviewed sooner.

## Add a migration guide

`ody` shows the maintainers' migration guide when an upgrade crosses a major version. It finds many of them by
itself: linked in the release notes, or as a file in the package's repository. The rest come from a list you
can edit, [`known-migration-guides.json`](src/Odyssey.Orchestration/Scanning/MigrationGuides/known-migration-guides.json).
The file is one array. Add an object like this inside it, and keep the objects sorted by their first repository:

```json
{
  "repositories": ["vercel/next.js"],
  "guides": {
    "9-13": "https://nextjs.org/docs/pages/guides/upgrading/version-{major}",
    "14-16": "https://nextjs.org/docs/app/guides/upgrading/version-{major}"
  }
}
```

- `repositories` are the GitHub repositories the packages are built in. Add the old name too when a repository
  was renamed.
- Each key in `guides` is the major the guide leads **to**, or a range of them. `{major}` becomes that number and
  `{previous}` the one before it.
- Link only the maintainers' own page, over `https`. Open the page for every major you list; skip a major that
  has none.
- Prefer an address that names the version. A "latest" page changes when the next major comes out.
- Every package built in the repository gets the guide. When some have version numbers of their own, name the
  packages the guide is for: `"packages": ["vite"]` keeps the Vite guides off `create-vite`.

No other code changes are needed: run the tests and open the PR. If you would rather not, open an issue with the
package, the major and the link, and we add it.

## Add a known source of release notes

`ody` finds release notes through the repository a package names. Some packages name none, or one without the notes. For those,
[`known-sources.json`](src/Odyssey.Orchestration/Discovery/KnownSources/known-sources.json) lists the GitHub repository
or the changelog web page, by ecosystem and package id, in alphabetical order:

```json
{
  "npm": {
    "highcharts": {
      "page": "https://changelog.highcharts.com/",
      "otherProducts": ["Highcharts Stock", "Highcharts Maps", "Highcharts Gantt"]
    },
    "some-package": "https://example.com/changelog"
  },
  "nuget": {
    "jQuery": "jquery/jquery"
  }
}
```

- Prefer the repository. List a web page only when no repository has the notes.
- `ody` reads the listed repository instead of the one the package names, for every version. So it must have the
  releases or the changelog of all of them.
- `ody` reads a listed web page in addition to the repository the package names. The page must be `https`, list every
  version under a heading of its own, such as "Highcharts v13.1.1", and hold them in its HTML, up to 4 MB. A page that
  only links to one page per version, or that fills itself with JavaScript, gives nothing.
- When the package ships several products and the page has a section for each, name the others in `otherProducts`, as
  their headings do, in one or two words of letters and digits. Their changes then open with the product's name in the
  report. Only one package can list a page.
- A workspace scanned before gets the missing notes at its next scans, 20 versions at a time. Notes it already has stay,
  even when they came from the wrong repository. To replace them, delete `.ody/ody.db`, then run `ody discover` and
  `ody scan`.
- Link only the maintainers' own repository, under its current name, or their own page, at the address it redirects to.
- Add a package only when `ody` misses its notes. In the PR, show the "Not found" section of `ody report show <package>`
  without your entry.

No other code changes are needed: run the tests and open the PR. If you would rather not, open an issue with the
package and the repository or page, and we add it.

## Build and test

You need the .NET SDK named in [`global.json`](global.json), and Node.js 22 or later for the npm channel.

```bash
dotnet build Odyssey.OpenCli.slnx
dotnet test --solution Odyssey.OpenCli.slnx
npm test --prefix npm   # the npm channel
build/checks.sh         # text checks the build cannot make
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
- A change users will notice adds a line under `[Unreleased]` in [`CHANGELOG.md`](CHANGELOG.md): one simple bullet,
  about one line, that says what changed for the user. Leave out how it worked before, edge cases and how it works
  inside. A breaking change may add a line that says what to do. The GitHub release notes are a copy of these bullets.

## Releases

Maintainers only. [`RELEASING.md`](RELEASING.md) covers cutting a release and what the workflow publishes.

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
