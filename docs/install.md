# Install ody

`ody` is a single self-contained binary. It needs no .NET or Node runtime, except when you install it as a
.NET tool or through npm.

It runs on Linux, macOS and Windows, each on x64 and arm64.

## Install script

```bash
# macOS / Linux
curl -fsSL https://raw.githubusercontent.com/odyscan/ody/main/install.sh | bash
```

```powershell
# Windows (PowerShell)
irm https://raw.githubusercontent.com/odyscan/ody/main/install.ps1 | iex
```

The script:

1. Finds your OS and CPU type.
2. Downloads the archive for them from the latest GitHub release, plus its `.sha256` file.
3. Stops if the archive's SHA-256 does not match.
4. Puts `ody` in `~/.ody/bin` (Windows: `%USERPROFILE%\.ody\bin`).
5. Adds that folder to `PATH` if it is not there yet (see [what the script changes](#what-the-script-changes)).
6. Runs `ody --version`.

`install.sh` needs `curl`, `tar`, and `sha256sum` or `shasum`.

### Options

Set these after the `|`, so they reach the script and not `curl`:

```bash
curl -fsSL https://raw.githubusercontent.com/odyscan/ody/main/install.sh | ODY_VERSION=<version> bash
```

| Variable | Default | What it does |
|---|---|---|
| `ODY_VERSION` | latest `v*` release | Install this version, from the [releases page](https://github.com/odyscan/ody/releases). Leave out the `v`. |
| `ODY_INSTALL_DIR` | `~/.ody/bin` | Install to this folder. |
| `ODY_REPO` | `odyscan/ody` | Download from this GitHub repository. |
| `ODY_RELEASE_PREFIX` | `v` | Tag prefix of the releases to look at. |

On Windows, set them in the session first, e.g. `$env:ODY_VERSION = '<version>'`.

### What the script changes

On macOS and Linux, when the install folder is not on `PATH`, `install.sh` adds one line to your shell's
startup file:

```bash
export PATH="$HOME/.ody/bin:$PATH" # added by ody installer
```

The file is `~/.zshrc` for zsh, `~/.bashrc` for bash, and `~/.profile` for any other shell. Running the
script again does not add the line twice. Open a new shell to pick it up.

On Windows, `install.ps1` adds the folder to your user `Path` variable. Open a new terminal to pick it up.

The scripts change nothing else.

## Package managers

```bash
brew install odyscan/tap/ody               # Homebrew (macOS, Linux)
winget install odyscan.ody                 # WinGet (Windows)
npm install -g @odyscan/ody                # npm: needs Node 22 or later; not on Alpine
dotnet tool install --global Odyscan.Ody   # .NET tool: needs the .NET 11 SDK or runtime
mise use -g github:odyscan/ody             # mise, through its github backend
```

The npm package gets the binary from your npm registry, so it also works where only an internal npm mirror is
reachable. The mirror must have the package for your platform too, such as `@odyscan/ody-linux-x64`.

Every channel installs the same release files. A new version reaches WinGet after the WinGet repository
reviews it, so it can show up there a day or so later than elsewhere.

## Check the download

The install scripts check the SHA-256 for you. To check an archive you downloaded yourself, compare it with
the `.sha256` file next to it on the release page:

```bash
sha256sum -c ody-linux-x64.tar.gz.sha256      # Linux
shasum -a 256 -c ody-osx-arm64.tar.gz.sha256   # macOS
```

Every release archive also has a signed build attestation. It proves that this repository's release
workflow built the file. Check it with the [GitHub CLI](https://cli.github.com/):

```bash
gh attestation verify ody-linux-x64.tar.gz --repo odyscan/ody \
  --signer-workflow odyscan/ody/.github/workflows/release.yml
```

The archives are named `ody-<os>-<arch>`: `linux`, `osx` or `win`, then `x64` or `arm64`. The Windows
archives are `.zip`, the rest `.tar.gz`.

## Check that it works

```bash
ody --version
ody --help
```

Bare `ody` opens the [interactive shell](quickstart.md#use-the-interactive-shell); type `exit` to leave it.

## Update

Run the install script again, or use your package manager:

```bash
brew upgrade ody
winget upgrade odyscan.ody
npm install -g @odyscan/ody@latest
dotnet tool update --global Odyscan.Ody
mise upgrade github:odyscan/ody
```

A new version may reset a workspace's store. When it does, `ody scan` reports nothing until you run
`ody discover` again. The [changelog](https://github.com/odyscan/ody/blob/main/CHANGELOG.md) says when.

## Uninstall

If you used an install script, delete the folder and the `PATH` line:

1. Delete `~/.ody/bin` (Windows: `%USERPROFILE%\.ody\bin`).
2. On macOS and Linux, remove the line ending in `# added by ody installer` from `~/.zshrc`, `~/.bashrc` or
   `~/.profile`. On Windows, remove the folder from your user `Path` in the environment variables settings.

With a package manager:

```bash
brew uninstall ody
winget uninstall odyscan.ody
npm uninstall -g @odyscan/ody
dotnet tool uninstall --global Odyscan.Ody
mise uninstall --all github:odyscan/ody    # then remove it from your global mise config
```

Then, if you want, delete:

- `~/.ody/trusted-hosts`, the hosts you trusted with `ody trust`.
- `~/.ody/logs/`, the logs of runs outside a repository.
- The `.ody/` folder in each repository you scanned.

Next: [Quickstart](quickstart.md).
