<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-dark.svg">
    <img src="docs/assets/logo.svg" alt="ody logo" width="96">
  </picture>
</p>

<h1 align="center">ody</h1>

<p align="center">
  <b>Know every change before you upgrade.</b><br>
  Change reports for your NuGet and npm dependencies, made on your own machine.
</p>

<p align="center">
  <a href="https://github.com/odyscan/ody/actions/workflows/ci.yml"><img src="https://github.com/odyscan/ody/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/odyscan/ody/releases/latest"><img src="https://img.shields.io/github/v/release/odyscan/ody" alt="Latest release"></a>
  <a href="https://www.npmjs.com/package/@odyscan/ody"><img src="https://img.shields.io/npm/v/@odyscan/ody" alt="npm"></a>
  <a href="https://www.nuget.org/packages/Odyscan.Ody"><img src="https://img.shields.io/nuget/v/Odyscan.Ody" alt="NuGet"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/odyscan/ody" alt="License"></a>
</p>

> [!WARNING]
> ody is in early preview. Expect bugs and rough edges.
> Report problems as a [GitHub issue](https://github.com/odyscan/ody/issues/new/choose).
> Security issues go to security@odyscan.com (see [SECURITY.md](SECURITY.md)).

`ody` finds the **NuGet** and **npm** packages a repository uses, checks their feeds for new versions, and
writes one markdown change report per upgrade. Each report gathers the release notes, changelog excerpts
and security advisories between your version and the new one, and calls out the breaking changes, so you
or a coding agent can act on it directly.

Everything stays on your machine. The inventory, scan state and reports live in `.ody/` inside the
repository you scan. There is no account, no server and no database to run.

## What a report looks like

A trimmed report for `commander`, locked at 13.1.0:

```markdown
# npm · commander 13.1.0 → 15.1.0

**Severity:** Critical
Compare: https://github.com/tj/commander.js/compare/v13.1.0...v15.1.0
**Declared in:** package.json

Severity: Critical, upgrade 13.1.0 → 15.1.0, 1 breaking change(s), 10 new feature(s)

## Versions in this upgrade
### 14.0.0
Release notes: https://github.com/tj/commander.js/releases/tag/v14.0.0
- *Breaking:* Commander 14 requires Node.js v20 or higher
…

## Breaking changes
- Switches from CommonJS to ES modules ("type": "module"); require() of this package fails.
```

## 🚀 Quick start

```bash
cd your-repo
ody discover            # find the packages your manifests and lock files use
ody scan                # check for new versions and write change reports
ody report list         # see which upgrades have a report
ody report show npm:commander
ody handoff             # list the open reports for a coding agent
```

`ody skills install` writes guides that teach a coding agent to run `discover`, `scan` and act on the
reports. `ody --help` covers every command. Bare `ody` opens an interactive shell with the same commands,
completion and highlighting.

## 📦 Install

```bash
# macOS / Linux
curl -fsSL https://raw.githubusercontent.com/odyscan/ody/main/install.sh | bash
```

```powershell
# Windows (PowerShell)
irm https://raw.githubusercontent.com/odyscan/ody/main/install.ps1 | iex
```

Homebrew, WinGet, npm, the .NET tool and mise work too. [Install](docs/install.md) lists them, and says
how to check the download, update and uninstall.

## 📖 Docs

Read them with search at [docs.odyscan.com/ody](https://docs.odyscan.com/ody/), or here:

- [Install](docs/install.md): every channel, checking the download, update and uninstall.
- [Quickstart](docs/quickstart.md): your first scan and report.
- [Commands](docs/commands.md): every command, option and exit code.
- [Use ody in CI](docs/ci.md): scan on a schedule and fail a build on a finding.
- [Use ody with coding agents](docs/agents.md): the bundled skills and the handoff document.
- [Reference](docs/reference.md): the files ody reads and writes, and its environment variables.
- [Security](docs/security.md): what ody trusts, what it sends, and what it never does.
- [Roadmap](docs/roadmap.md): what is released, being built and planned.

## How ody fits with Dependabot and Renovate

Dependabot and Renovate open pull requests that bump versions. `ody` does not bump anything: it tells you
what changed between the version you have and the one you could move to, and how risky that move is. Use
them together: let a bot open the bump, and read the `ody` report before you merge it.

## 🔒 Security

`ody scan` is built to be safe to point at a repository you have not read and do not trust. It never runs
repository code, never sends a registry credential to a host that only the scanned repository named, and
never stores a credential. [The security model](docs/security.md) explains the trust boundary and what it
leaves out on purpose. To report a vulnerability, see [SECURITY.md](SECURITY.md).

## Contributing

Bug reports, fixes and docs are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first; features start
as an issue.

## License

Apache-2.0. See [LICENSE](LICENSE).
