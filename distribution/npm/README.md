# @odyscan/ody — npm channel for the `ody` CLI

npm distribution channel for the open-source Odyssey CLI (`ody`): local-first
dependency change detection for NuGet and npm.

```bash
npm install -g @odyscan/ody
ody --help
```

## How it works

The package contains no compiled code. On install, a postinstall hook detects
your OS and architecture, downloads the matching self-contained single-file
binary from the [`ody` GitHub releases](https://github.com/odyscan/ody/releases)
(asset contract `ody-{os}-{arch}.{tar.gz|zip}` + `.sha256`), verifies the
SHA-256 checksum and unpacks it inside the package.

If install scripts are disabled (`npm --ignore-scripts`, pnpm defaults), the
`ody` command downloads the binary lazily on first run instead of failing.

## Environment overrides

Same variables as the install scripts:

| Variable | Default | Purpose |
|---|---|---|
| `ODY_VERSION` | package version | pin a release version |
| `ODY_REPO` | `odyscan/ody` | download from another `<owner>/<repo>` |
| `ODY_RELEASE_PREFIX` | `v` | release tag prefix |
| `ODY_INSTALL_DIR` | `<package>/vendor` | install dir for the bin shim's lazy fallback (same meaning as in install.sh) |

## Requirements

Node `>= 22` and `tar` on `PATH` (present on macOS, Linux and Windows 10+).
Everything else — security model, usage, the other install channels — is
documented in the [`ody` README](https://github.com/odyscan/ody#readme).
