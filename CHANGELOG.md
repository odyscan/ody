# Changelog

Notable changes to `ody`, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/). A release's GitHub notes are its section
below, so add each change under Unreleased as it lands.

## [Unreleased]

## [0.1.1] - 2026-12-11

### Security

- The binaries bundle .NET runtime 11.0.1, which carries Microsoft's security fixes for 11.0.0.

## [0.1.0] - 2026-12-09

### Added

- `ody discover` finds the NuGet and npm packages a repository's manifests and lock files use.
- `ody scan` checks them for new versions and writes one change report per upgrade, with release notes,
  changelog excerpts and OSV security advisories.
- `ody report`, `ody handoff`, `ody track`, `ody untrack` and `ody manage` work with the inventory and
  the reports.
- `ody search` and `ody details` look up packages on the public NuGet and npm registries.
- `ody trust` manages the hosts allowed to receive registry credentials.
- `ody skills install` writes guides for coding agents.
- Install scripts for macOS, Linux and Windows, plus Homebrew, WinGet, npm, the .NET tool and mise.

[Unreleased]: https://github.com/odyscan/ody/compare/v0.1.1...HEAD
[0.1.1]: https://github.com/odyscan/ody/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/odyscan/ody/releases/tag/v0.1.0
