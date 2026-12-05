# WinGet channel — `odyscan.ody`

`ody` is distributed through the official winget catalog
([microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs)) under the
permanent identifier **`odyscan.ody`**:

```powershell
winget install odyscan.ody
```

## How updates arrive

The [`release`](https://github.com/odyscan/ody/blob/main/.github/workflows/release.yml) workflow
submits the new-version manifest PR to `microsoft/winget-pkgs` on every
`v*` release via the community `winget-releaser` action, gated on the
`WINGET_TOKEN` secret. The identifier, publisher and installer URLs are
configured there — no manifests are maintained in this repository.

## One-time (org-side) prerequisites

1. A maintainer forks `microsoft/winget-pkgs` under the `odyscan` org.
2. A PAT with `public_repo` scope on that fork is stored as the `WINGET_TOKEN`
   secret of `odyscan/ody`.
3. The **first** `odyscan.ody` manifest is submitted manually to
   `microsoft/winget-pkgs` (one PR — the action can only update packages the
   catalog already knows). Everything after the first release is automated.
