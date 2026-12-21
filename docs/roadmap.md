# Roadmap

What `ody` does now, what is being built, and what is planned.

**This roadmap is a plan, not a promise.** Items may change, move or be dropped, and none has a date.

You set the order. To ask for a feature, [open an issue](https://github.com/odyscan/ody/issues/new/choose).
To move an item up, add a 👍 to its issue or comment with what you need it for. What users ask for and run
into comes first.

## Released

- **Discover** the NuGet and npm packages a repository uses, from its manifests and lock files.
- **Scan** them for new versions and write one change report per upgrade: release notes and changelogs from
  GitHub, the breaking changes found in them, and security advisories, including for transitive packages.
- **Handoff**: open reports as one document for a coding agent, plus bundled agent skills.
- **Private feeds** with the credentials your NuGet and npm configs already hold.
- **Install** from GitHub releases, Homebrew, WinGet, npm, the .NET tool and mise.

In 0.2.0, readable output for people and agents, and more release notes:

- Reports shown as a short digest by default: advisories and breaking changes first, counts for the rest.
- `handoff` as an index the agent drills into, instead of every report at once.
- Color, a one-line progress spinner, and logs written to a file instead of the console.
- `scan` looks up release-note sources for every package, with no time limit; `discover` stays offline.
- **Less noise**: no prereleases inside a report's range, and fewer requests per scan (odyscan/ody#50).
- **More changelogs**: found by listing the repository, read as they were at each version's tag, and read
  from inside the published package (odyscan/ody#51).

## Being built: more and better release notes

The epic is odyscan/ody#60. In short:

- **Migration guides**: each report that crosses a major version points to the maintainers' guide for it
  (odyscan/ody#52).
- **Release notes that are only a link**, and notes published as HTML pages (odyscan/ody#53).
- **Packages with weak metadata**: find the repository from build provenance and other public maps
  (odyscan/ody#54).
- **Breaking changes the notes miss**: from changes in the package's metadata and public API
  (odyscan/ody#57).
- **Your coding agent picks up where ody stops**: reports list what ody could not resolve, with the URLs it
  found (odyscan/ody#58).

`ody` stays deterministic: it calls no AI model, and works fully without one.

## Later

- **More ecosystems**: Maven and Gradle, PyPI, Go.
- **More places to read**: GitLab, Bitbucket and other forges; commit history when there are no notes;
  upgrade tools a package declares, such as Angular's `ng update` migrations (odyscan/ody#59).
- **npm install without a download step**: the binary in per-platform npm packages (odyscan/ody#22).
