# Releasing ody

Maintainers only. A release is one pushed tag; [`release.yml`](.github/workflows/release.yml) does the rest.

## Cut a release

1. In [`CHANGELOG.md`](CHANGELOG.md), rename `[Unreleased]` to `[<version>] - <date>`, add a new empty
   `[Unreleased]` above it, and update the links at the bottom. The workflow takes the release notes from
   this section and stops before building if it is missing.
2. Merge that change to `main`.
3. Tag the merged commit `v<version>` and push the tag.

To try the build without releasing, run the workflow by hand (`workflow_dispatch`). It builds and
smoke-tests every binary and publishes nothing.

## What the workflow publishes

It builds a self-contained binary per platform and attaches these to the GitHub release:

- `ody-{os}-{arch}.tar.gz` (Linux, macOS) or `.zip` (Windows), each with a `.sha256` file. The `expected`
  list in `release.yml` holds the exact names. The install scripts, the Homebrew formula, the npm package,
  WinGet and mise all download by these names, so a rename breaks every channel.
- `ody.rb`, the Homebrew formula, filled in with this release's checksums.
- A signed build attestation for every archive and the NuGet package.

Then it publishes to each channel whose secret or variable exists. A missing one skips that step; it never
fails the release.

| Channel | Needs | What happens |
|---|---|---|
| .NET tool | `NUGET_USER` variable | Logs in to nuget.org with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) as that user and pushes `Odyscan.Ody`. No key is stored. NuGet versions are immutable, so pushing a version twice fails. |
| Homebrew | `HOMEBREW_TAP_TOKEN` | Replaces `Formula/ody.rb` in [`odyscan/homebrew-tap`](https://github.com/odyscan/homebrew-tap). |
| npm | `NPM_PUBLISH` variable set to `true` | Sets the version in [`npm/`](npm/) and publishes `@odyscan/ody` with [Trusted Publishing](https://docs.npmjs.com/trusted-publishers). No token is stored. The package holds only a downloader; it fetches the binary from the GitHub release on install. |
| WinGet | `WINGET_TOKEN` | Opens a PR to `microsoft/winget-pkgs` with the new `odyscan.ody` manifest. It runs in its own job, after the release. It only updates a package already in WinGet, so it submits nothing until the first version is accepted ([below](#winget-needs-a-first-version)). |
| mise | none | mise reads the GitHub release directly, so there is nothing to publish. |

## WinGet needs a first version

The WinGet job submits updates only. The first version goes in by hand as a "New package" PR to
`microsoft/winget-pkgs`, and a volunteer moderator must approve it. Until it merges, `odyscan.ody` is not in
WinGet and the job has nothing to update. Once it merges, re-run the "Update the WinGet manifest" job of the
latest release to submit that version; later releases go to WinGet on their own.

`WINGET_TOKEN` is a classic personal access token with the `public_repo` scope, from the account whose fork of
`winget-pkgs` opens the PRs.

## When a release fails halfway

Re-run the failed jobs. Creating the GitHub release falls back to re-uploading its assets, and the Homebrew
step overwrites the formula. The NuGet push is the exception: if it succeeded the first time, the re-run
fails there and skips the Homebrew and npm steps after it, so publish those two by hand.
