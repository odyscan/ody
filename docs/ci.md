# Use ody in CI

In CI, ody runs the same way as on your machine: `discover`, then `scan`, then read the reports. Commit
nothing from `.ody/`. Each run starts from an empty store and finds everything again.

## GitHub Actions

```yaml
name: dependency reports

on:
  schedule:
    - cron: '0 6 * * 1'   # every Monday
  workflow_dispatch: {}

permissions:
  contents: read

jobs:
  ody:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - name: Install ody
        env:
          ODY_VERSION: '<version>'   # a version from https://github.com/odyscan/ody/releases, without the v
        run: |
          curl -fsSL https://raw.githubusercontent.com/odyscan/ody/main/install.sh | bash
          echo "$HOME/.ody/bin" >> "$GITHUB_PATH"

      - name: Scan
        env:
          GITHUB_TOKEN: ${{ github.token }}   # release notes past 60 requests an hour
        run: |
          ody discover
          ody scan
          ody handoff > ody-handoff.md

      - uses: actions/upload-artifact@v4
        with:
          name: ody-reports
          path: ody-handoff.md
```

Pin `ODY_VERSION` so a new release does not change your build without a commit. Pin the actions to a
commit SHA if your policy asks for it.

`ody scan` exits 1 when any integration failed to scan, for example when a registry timed out, or when it
could not save the results for transitive packages. It still scans the rest and prints the result.
`summary.failed` in the JSON counts the failed integrations but not the second case, so check the exit code
too.

## Fail the build on a finding

ody does not fail a build because a report exists. Decide what should fail it, and check the JSON. To fail
on any open Critical report:

```bash
set -euo pipefail
ody discover
ody scan
ody report list --json > reports.json
critical=$(jq '[.reports[] | select(.severity == "Critical")] | length' reports.json)
if [ "$critical" -gt 0 ]; then
  ody report list
  exit 1
fi
```

## Private feeds

A scan reads the credentials for your feeds from `.npmrc` and `nuget.config`, as npm and NuGet do. If the
repository's own config names a feed host, ody does not send it a credential until you trust that host
(see [security](security.md#the-trust-boundary)). In CI, trust the host with an environment variable:

```yaml
env:
  ODY_ALLOWED_CREDENTIAL_HOSTS: pkgs.corp.example,nexus.corp:8081
```

A held-back credential does not fail the scan. To fail on it, check `credentialDenials`:

```bash
set -euo pipefail
ody scan --json > scan.json
jq -e '.credentialDenials | type == "array" and length == 0' scan.json > /dev/null ||
  { echo "a credential was held back"; exit 1; }
```

## Read the JSON

Every command prints one JSON object with `--json`. Each has `command` and `path`. The fields most useful
in CI:

`ody scan --json`:

| Field | What it holds |
|---|---|
| `results[]` | One entry per integration: `ecosystem`, `identifier`, `currentVersion`, `status`, `reportsCreated`, `securityAdvisories`, `error` |
| `credentialDenials[]` | The credentials held back. Empty when none were. |
| `parkedSources[]` | The release-note sources the scan stopped asking: `sourceType`, `reason` (`rate-limited`, `failing` or `unreachable`), `integrations`, `versionsWithoutNotes`, `remedy` (null when there is none). Empty when none were. |
| `notesGaps[]` | The versions left without release notes, one entry per reason: `reason` (display text, such as `github-releases: returned nothing`), `versions`, `largest[]` (the three packages with the most: `identifier`, `versions`), `otherPackages`. Empty when every version has notes. |
| `summary.scanned`, `summary.reportsCreated`, `summary.securityAdvisories`, `summary.failed` | Totals for the run |

`ody report list --json`:

| Field | What it holds |
|---|---|
| `reports[]` | `ecosystem`, `package`, `fromVersion`, `toVersion`, `severity`, `status` |
| `summary.total` | Reports listed |
| `summary.suppressed` | Of those, the ones hidden because the integration is frozen (only with `--all`) |

`severity` is `Critical`, `High`, `Medium` or `Low`; see [the quickstart](quickstart.md#read-the-reports).

`ody handoff --json` lists the reports the index keeps, each with `advisories`, `breakingChanges`, `removedApis` (a count),
`deprecations`, `compatibilityNotes` and `show`, the command for its digest. `migrationGuides` lists each
guide once, with its `major` (`null` when it names none), its `url` and the `packages` it applies to. `more`
names the upgrades the index shrank, and `document` holds the index as Markdown. `summary.total` counts every
report in scope, so it is `reports` plus `more.count`.

Field names are not yet a stable interface. Until 1.0, check the [changelog](https://github.com/odyscan/ody/blob/main/CHANGELOG.md)
when you update ody.
