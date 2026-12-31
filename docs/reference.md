# Reference

## What ody reads

ody reads files. It never builds, restores or runs anything from the repository.

### NuGet (`nuget`)

| File | What ody takes from it |
|---|---|
| `*.csproj`, `*.fsproj`, `*.vbproj` | `PackageReference` entries |
| `Directory.Packages.props` | Central package versions, and properties that names and versions use |
| `Directory.Build.props` | The target frameworks its projects inherit, and properties that names and versions use |
| `packages.config` | Packages of older projects |
| `packages.lock.json` | The versions restore picked |
| `.config/dotnet-tools.json` | .NET local tools |
| `nuget.config` | Feeds and their credentials |

A version such as `1.2.3` is the lowest NuGet may pick, so ody takes the lock file's version when there is
one. Only `[1.2.3]` pins one exact version, which makes the integration *frozen*.

A version can name MSBuild properties, such as `$(AspNetVersion)`. ody looks in the same file, then in the nearest
`Directory.Packages.props` and `Directory.Build.props`. The version is unknown when a property isn't set there, is set
under a condition, or uses a property function. Two cases can give another version than restore uses:

- Imports are not followed, so ody misses a property that an imported file or `Directory.Build.targets` changes.
- A version in `Directory.Packages.props` doesn't see a property that a single project below it overrides.

A package name can use properties the same way, such as `$(JsonPackage)`. ody leaves the package out when it can't tell
the name, as for a list of items such as `@(SharedPackages)`.

A project's target frameworks can use properties the same way, such as `$(DefaultTfm)`. When one can't be resolved, ody
stores no target framework for that project. A target framework set under a condition is ignored.

### npm (`npm`)

| File | What ody takes from it |
|---|---|
| `package.json` | `dependencies`, `devDependencies`, `peerDependencies`, `optionalDependencies` |
| `package-lock.json`, `yarn.lock`, `pnpm-lock.yaml` | The versions installed |
| `.nvmrc`, `.node-version` | The project's Node version |
| `.npmrc` | Registries and their credentials |

An exact version such as `"1.2.3"` makes the integration *frozen*. A range such as `"^1.2.3"` does not.

Reports for a frozen integration are hidden from `ody report list` unless the pinned version has a security
advisory. `--all` shows them.

### Online sources

`ody scan` reads:

- The package registry or feed: nuget.org, the npm registry, or the feeds your config names.
- GitHub releases and changelogs, and RSS feeds, for release notes. For a few packages, the changelog page on the
  vendor's website.
- [jsDelivr](https://www.jsdelivr.com/), for the changelog an npm package from the public registry ships, when
  no other source has notes for a version.
- The [OSV](https://osv.dev/) database, for security advisories.

## Files ody writes

| Path | What it holds |
|---|---|
| `.ody/ody.db` in the repository | The integrations, their versions and the change reports. A SQLite database. |
| `.ody/logs/` in the repository | The logs of the last 10 runs. |
| `~/.ody/logs/` | The logs of the last 10 runs outside a repository: `search`, `details`, `trust` and the shell. |
| `~/.ody/trusted-hosts` | The hosts you trusted with `ody trust`. One per line. |
| `~/.ody/bin/ody` | The binary, when you used an install script. |
| `.agents/skills/` in the repository | The guides `ody skills install` writes. |

ody writes a `.gitignore` into `.ody/` that leaves the whole folder out of git. The store holds your machine's
view of the repository, and a fresh clone builds its own with `ody discover`.

A new ody version may change the store's layout. When it does, ody starts the store over: your tracking
choices are kept, and the next `ody discover` and `ody scan` fill in the rest.

## Environment variables

| Variable | What it does |
|---|---|
| `GITHUB_TOKEN`, `GH_TOKEN` | A GitHub token for release notes. See [security](security.md#a-github-token-for-release-notes). |
| `ODY_ALLOWED_CREDENTIAL_HOSTS` | Hosts allowed to receive registry credentials, split by commas. See [security](security.md#granting-trust). |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Sends traces, metrics and logs to this OpenTelemetry collector. |
| `OTEL_EXPORTER_OTLP_TRACES_ENDPOINT`, `OTEL_EXPORTER_OTLP_METRICS_ENDPOINT`, `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` | The same, for one signal. |

Telemetry is off unless one of the four `OTEL_EXPORTER_OTLP_*ENDPOINT` variables is set. There is no
default collector. When it is on, ody also reads the other standard `OTEL_*` variables, such as
`OTEL_SERVICE_NAME`.

ody also reads the variables your `.npmrc` and `nuget.config` refer to, such as `${NPM_TOKEN}`.

The install scripts read `ODY_VERSION`, `ODY_INSTALL_DIR`, `ODY_REPO` and `ODY_RELEASE_PREFIX`. See
[install](install.md#options).
