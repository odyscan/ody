# Distribution channels

Every channel delivers the same per-RID, self-contained single-file `ody`
binaries from `v*` GitHub releases (asset names:
`ody-{os}-{arch}.{tar.gz|zip}` + `.sha256`). The
[`release`](https://github.com/odyscan/ody/blob/main/.github/workflows/release.yml) workflow
publishes to each channel whose org secret exists. A missing secret skips that
step with a note; it never fails the release.

| Channel | Install | Directory |
|---|---|---|
| Install scripts | `curl … install.sh` / `irm … install.ps1` | [`../install.sh`](../install.sh), [`../install.ps1`](../install.ps1) |
| .NET tool | `dotnet tool install --global Odyscan.Ody` | [`../src/Odyssey.OpenCli`](../src/Odyssey.OpenCli) |
| Homebrew | `brew install odyscan/tap/ody` | [`homebrew-tap/`](homebrew-tap/) |
| WinGet | `winget install odyscan.ody` | [`winget/`](winget/) |
| npm | `npm install -g @odyscan/ody` | [`npm/`](npm/) |
| mise | `mise use -g ubi:odyscan/ody` | [`mise/`](mise/) |

## Org-side prerequisites (one-time, before the first live release)

1. **Homebrew** — create `odyscan/homebrew-tap` (README from
   [`homebrew-tap/`](homebrew-tap/)); store a PAT with repo contents write on
   it as the `HOMEBREW_TAP_TOKEN` secret.
2. **npm** — create the `@odyscan` org on npmjs.com; store an automation
   token as the `NPM_TOKEN` secret.
3. **WinGet** — fork `microsoft/winget-pkgs` under `odyscan`; store a classic
   PAT (`public_repo` scope) as the `WINGET_TOKEN` secret; submit the first
   `odyscan.ody` manifest manually (see [`winget/`](winget/)).
4. **mise** — submit the registry entry PR to `mise-plugins/mise-registry`
   (see [`mise/`](mise/)).
5. **dotnet tool** — already automated via `NUGET_API_KEY`.
