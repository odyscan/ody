# Releasing ody

Maintainers only. A release is one pushed tag; [`release.yml`](.github/workflows/release.yml) does the rest.

## Cut a release

1. In [`CHANGELOG.md`](CHANGELOG.md), rename `[Unreleased]` to `[<version>] - <date>`, add a new empty
   `[Unreleased]` above it, and update the links at the bottom. The workflow takes the release notes from
   this section and stops before building if it is missing.
   Read the whole section first and cut it down: one short bullet per change, small related fixes as one.
2. Merge that change to `main`.
3. Update the WinGet fork ([why](#winget-needs-an-up-to-date-fork)):
   `gh repo sync odyscan/winget-pkgs --source microsoft/winget-pkgs --branch master`
4. Tag the merged commit `v<version>` and push the tag.

To try the build without releasing, run the workflow by hand (`workflow_dispatch`). It builds and
smoke-tests every binary, builds the npm packages and publishes nothing.

## What the workflow publishes

It builds a self-contained binary per platform and attaches these to the GitHub release:

- `ody-{os}-{arch}.tar.gz` (Linux, macOS) or `.zip` (Windows), each with a `.sha256` file. The `expected`
  list in `release.yml` holds the exact names. The install scripts, the Homebrew formula, WinGet and
  mise download by these names, and the npm packages are built from them, so a rename breaks every channel.
- `ody.rb`, the Homebrew formula, filled in with this release's checksums.
- A signed build attestation for every archive and the NuGet package.

Then it publishes to each channel whose secret or variable exists. A missing one skips that step; it never
fails the release.

| Channel | Needs | What happens |
|---|---|---|
| .NET tool | `NUGET_USER` variable | Logs in to nuget.org with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) as that user and pushes `Odyscan.Ody`. No key is stored. NuGet versions are immutable, so pushing a version twice fails. |
| Homebrew | `HOMEBREW_TAP_TOKEN` | Replaces `Formula/ody.rb` in [`odyscan/homebrew-tap`](https://github.com/odyscan/homebrew-tap). |
| npm | `NPM_PUBLISH` variable set to `true` | Builds one package per platform, such as `@odyscan/ody-linux-x64`, from the release archives, and publishes them and then `@odyscan/ody` with [Trusted Publishing](https://docs.npmjs.com/trusted-publishers). No token is stored. It runs in its own job. A prerelease version goes to the `next` tag. A new platform package needs [a first version](#a-new-npm-package-needs-a-first-version). |
| WinGet | `WINGET_TOKEN` | Opens a PR to `microsoft/winget-pkgs` with the new `odyscan.ody` manifest. It runs in its own job, after the release. It only updates a package already in WinGet, so it submits nothing until the first version is accepted ([below](#winget-needs-a-first-version)). |
| mise | none | mise reads the GitHub release directly, so there is nothing to publish. |

## WinGet needs a first version

The WinGet job submits updates only. The first version goes in by hand as a "New package" PR to
`microsoft/winget-pkgs`, and a volunteer moderator must approve it. Until it merges, `odyscan.ody` is not in
WinGet and the job has nothing to update. Once it merges, re-run the "Update the WinGet manifest" job of the
latest release to submit that version; later releases go to WinGet on their own.

## WinGet needs an up-to-date fork

The WinGet job opens its PRs from the `odyscan/winget-pkgs` fork, and updates the fork first. `WINGET_TOKEN` is a
classic personal access token with only the `public_repo` scope, so GitHub refuses that update when it brings in a
changed workflow file. The job then fails with "refusing to allow a Personal Access Token to create or update
workflow". Update the fork with the command in [Cut a release](#cut-a-release), then re-run the job.

## A new npm package needs a first version

Trusted Publishing can only be set up for a package that exists, so the first version of a platform package goes in
by hand. npm drops the setup when no release uses it within 2 days, so do this right before the release. It needs
npm 11.15 or later, `npm login`, and two-factor authentication on the account.

```bash
for platform in linux-x64 linux-arm64 darwin-x64 darwin-arm64 win32-x64 win32-arm64; do
  name="@odyscan/ody-$platform"
  folder="$(mktemp -d)"
  echo "{\"name\": \"$name\", \"version\": \"0.0.0\", \"description\": \"Placeholder. Install @odyscan/ody.\"}" > "$folder/package.json"
  npm publish "$folder" --access public
  npm trust github "$name" --repo odyscan/ody --file release.yml --allow-publish --yes
  npm access set mfa=publish "$name"   # no publishing with tokens; Trusted Publishing still works
  sleep 2
done
```

## When a release fails halfway

Re-run the failed jobs. Creating the GitHub release falls back to re-uploading its assets, the Homebrew step
overwrites the formula, and the npm job skips the packages it already published. The NuGet push is the exception:
if it succeeded the first time, the re-run fails there and skips the Homebrew step after it, so update the formula
by hand.
