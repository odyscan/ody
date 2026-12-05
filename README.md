<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-dark.svg">
    <img src="docs/assets/logo.svg" alt="ody logo" width="96">
  </picture>
</p>

<h1 align="center">ody</h1>

<p align="center">
  <b>Know what breaks before you upgrade.</b><br>
  Change reports for your NuGet and npm dependencies, made on your own machine.
</p>

<p align="center">
  <a href="https://github.com/odyscan/ody/actions/workflows/ci.yml"><img src="https://github.com/odyscan/ody/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/odyscan/ody/releases/latest"><img src="https://img.shields.io/github/v/release/odyscan/ody" alt="Latest release"></a>
  <a href="https://www.npmjs.com/package/@odyscan/ody"><img src="https://img.shields.io/npm/v/@odyscan/ody" alt="npm"></a>
  <a href="https://www.nuget.org/packages/Odyscan.Ody"><img src="https://img.shields.io/nuget/v/Odyscan.Ody" alt="NuGet"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/odyscan/ody" alt="License"></a>
</p>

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
ody report show -i commander
ody handoff             # put the open reports into one document for a coding agent
```

`ody skills install` writes guides that teach a coding agent to run `discover`, `scan` and act on the
reports. `ody --help` covers every command.

## 📦 Install

`ody` ships as a self-contained binary, so you do not need a .NET runtime.

```bash
# macOS / Linux
curl -fsSL https://raw.githubusercontent.com/odyscan/ody/main/install.sh | bash
```

```powershell
# Windows (PowerShell)
irm https://raw.githubusercontent.com/odyscan/ody/main/install.ps1 | iex
```

Or with a package manager:

```bash
brew install odyscan/tap/ody        # Homebrew (macOS, Linux)
npm install -g @odyscan/ody         # npm (postinstall downloads the binary)
dotnet tool install --global Odyscan.Ody   # .NET tool (needs the .NET 11 SDK or runtime)
winget install odyscan.ody          # WinGet (Windows)
mise use -g ubi:odyscan/ody         # mise (ubi backend)
```

<details>
<summary>Install script options</summary>

Both scripts find your OS and architecture, download the latest release from GitHub, check its SHA-256
checksum and stop if it does not match, install to `~/.ody/bin` (Windows: `%USERPROFILE%\.ody\bin`) and
put it on `PATH`. Each script's header lists these options:

- Pin a version with `curl -fsSL … | ODY_VERSION=<version> bash`. The form
  `ODY_VERSION=<v> curl … | bash` sets the variable for `curl`, not for the installer.
- Install somewhere else with `ODY_INSTALL_DIR`.
- Use a different release source with `ODY_REPO` / `ODY_RELEASE_PREFIX`.

Each channel's files and setup are described under [`distribution/`](distribution/).

</details>

Every release archive has a signed build attestation, which proves this repo's release workflow built it.
To check an archive you downloaded yourself:

```bash
gh attestation verify ody-linux-x64.tar.gz --repo odyscan/ody \
  --signer-workflow odyscan/ody/.github/workflows/release.yml
```

## ⚙️ How it works

```mermaid
flowchart LR
    A["Manifests and<br>lock files"] -->|ody discover| B[("Inventory<br>in .ody/")]
    B -->|ody scan| C["NuGet and npm<br>feeds"]
    C --> D["Release notes, changelogs,<br>OSV advisories"]
    D --> E["One report<br>per upgrade"]
    E -->|ody handoff| F["You or a<br>coding agent"]
```

`ody` reads files and makes HTTPS requests. It never builds, restores or runs anything from the repository.
Release notes come from GitHub, which allows 60 requests an hour without a token. Set `GITHUB_TOKEN` or
sign in with `gh auth login` to raise that to 5,000.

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
