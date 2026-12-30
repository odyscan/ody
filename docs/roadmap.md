# Roadmap

What `ody` does now, and what is planned.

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

In 0.3.0, migration guides, and fewer breaking changes missed:

- **Migration guides**: each report that crosses a major version points to the maintainers' guide for it, when
  one is found (odyscan/ody#52).
- **Release notes that are only a link**, and notes published as HTML pages (odyscan/ody#53).
- **Package links that redirect** to a GitHub repository are followed (odyscan/ody#54).
- **The right text for each version**: more changelog heading styles, and each package's own part of a release
  that covers many.
- Reports and `handoff` styled for reading on a terminal, and package names completed with Tab in the shell.

In 0.4.0, breaking changes the notes leave out, and faster scans:

- **A compare link** on each report, to the code changes between the two versions (odyscan/ody#56).
- **Breaking changes the notes miss**: from changes in the package's metadata and public API
  (odyscan/ody#57).
- **Your coding agent picks up where ody stops**: reports list what ody could not find, with the links it came
  across (odyscan/ody#58).
- **A list of known sources**, open to pull requests: repositories for packages that name none or the wrong one,
  and changelog web pages for packages with no notes on GitHub (odyscan/ody#55).
- **Faster scans**: several packages at once, and a repeat scan reuses the release notes it already found.

`ody` stays deterministic: it calls no AI model, and works fully without one.

## Later

- **More ecosystems**: Maven and Gradle, PyPI, Go.
- **More places to read**: GitLab, Bitbucket and other forges; commit history when there are no notes;
  upgrade tools a package declares, such as Angular's `ng update` migrations (odyscan/ody#59).
- **The changelog inside a NuGet package**, for versions with no notes anywhere else (odyscan/ody#129).
