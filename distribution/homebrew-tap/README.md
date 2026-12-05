# odyscan/homebrew-tap

Homebrew tap for the open-source Odyssey CLI (`ody`) — local-first dependency
change detection for NuGet and npm.

## Install

```bash
brew install odyscan/tap/ody
```

Or `brew tap odyscan/tap` and then `brew install ody`.

## How formulas arrive here

The [`release`](https://github.com/odyscan/ody/blob/main/.github/workflows/release.yml) workflow
renders `Formula/ody.rb` from the real per-RID checksums of each `v*`
release and pushes it to this repository — the formula attached to each GitHub
release is the same file. No formula is edited by hand.
