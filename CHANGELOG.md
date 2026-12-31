# Changelog

Notable changes to `ody`, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/). A release's GitHub notes are its section
below, so add each change under Unreleased as it lands.

## [Unreleased]

### Fixed

- `ody discover` reads a NuGet project's target framework when it is kept in an MSBuild property.
- A changelog that release notes link to, or that ships in an npm package, is asked for again after a short failure.
- A jsDelivr rate limit is no longer reported as a GitHub one.

## [0.4.0] - 2026-12-31

### Breaking

- The first `ody` command after the update empties the workspace database, `.ody/ody.db`, because its format changed.
  Run `ody discover`, then `ody scan`, to fill it again. Packages you chose not to track stay that way. The command says
  so when it happens.
- The npm package no longer reads `ODY_VERSION`, `ODY_REPO`, `ODY_RELEASE_PREFIX` and `ODY_INSTALL_DIR`. For another
  version, run `npm install -g @odyscan/ody@<version>`. The install scripts still read them.
- The npm package no longer falls back to GitHub, so an install without optional dependencies, or from a mirror without
  the package for your platform, has no binary. `ody` then says which package is missing.

### Added

- Each upgrade report links the GitHub page that compares the two versions, as `Compare:` at the top and as
  `compareUrl` in `--json`. The link uses the repository's own tags. A version without a tag uses the commit that npm or
  NuGet records for it. When neither is found, there is no link. The tags are read once per repository and cost no
  GitHub API quota.
- Reports find more breaking changes by comparing what the registry says about the two versions, for when the release
  notes leave them out:
  - An import path removed from an npm package's `exports` map, such as `ai/react` in `ai` 5, is a breaking change.
  - A higher minimum Node version, a peer dependency that drops a major version it accepted, and a dropped .NET target
    framework that no remaining one covers are breaking changes in a major upgrade (or from 0.4 to 0.5), and
    compatibility notes in a smaller one.
  - A package's first `exports` map and new major versions of a NuGet package's dependencies are compatibility notes.
- A major upgrade of a NuGet package (or from 0.4 to 0.5) lists the types and members the new version removed, under
  "Removed from the public API", and what it newly marks `[Obsolete]`, under Deprecations. ody downloads both versions
  of the package for this, once per open upgrade, and reads the assemblies without running them. It compares them for the
  newest target framework that can use both.
  - Only names that are gone count: an overload that is gone while another stays is not listed. Names in an
    `Internal` namespace or starting with `_` are left out. A type the package moved to one of its dependencies without a forwarder is listed as removed.
  - A removal makes the report Critical. The report shows the first 20 types; `report show --json` has all of them in
    `removedApis`, and `publicApiNotCompared` says why a package was not compared, such as a file over 100 MB.
  - Open reports from an earlier ody get this at the next scan.
- A major upgrade of an npm package gets the same list, read from the `.d.ts` files it ships: import paths that are gone,
  exports an import path no longer has, and members lost from classes, interfaces, enums, namespaces and plain object
  types. `NextConfig` losing `eslint` in `next` 16 is one. New `@deprecated` marks go under Deprecations.
  - Without an `exports` map, only the main file and those in the package's top folder count as public.
  - What ody can't follow is left out, never listed as removed: exports passed on from another package, and members of a
    type that is built from other types or extends one from outside the package. A package without type definitions,
    such as `express`, is not compared.
  - A name lost from several import paths is listed once, under the shortest.
  - Names marked `@internal` or starting with `_` or `ɵ` are left out.
- Reports list what ody could not find, with the links it came across, so a coding agent can pick up from there.
  `report show` has a "Not found" section with the number of versions without release notes, the major versions without a
  migration guide, and up to five links: the page a NuGet package names for its release notes, the changelog, the releases
  page and the homepage. `report show --json` has it all in `unresolved`; `handoff --json` has the same with only the
  number of versions, and an entry in `handoff` says how many versions have no notes. The `ody-apply` skill tells agents
  to open these links first; run `ody skills install --force` to update it.
- Release notes for packages that name no repository, or the wrong one, from a list in this repository that anyone can add
  to: `jQuery`, `jQuery.Validation`, `knockoutjs`, `Modernizr` and `Microsoft.jQuery.Unobtrusive.Validation` on NuGet,
  `handsontable` and the older versions of `pdfjs-dist` on npm. Workspaces scanned before get them at
  the next scans, 20 versions per package at a time.
- Release notes for `highcharts`, read from the vendor's changelog page. The same list can now name a web page that has
  every version, for packages whose repository has no notes. Changes in Highcharts Stock, Maps and Gantt, which the
  package ships too, open with the product's name.
- When a package moved to another GitHub repository, the versions from before the move get their release notes from the
  previous one. `primeng` is an example: the repository it moved to is not public, so none of its versions had notes.
- A collapsible section on a release notes page, such as "Upgrade notes", counts as a section, so its items are listed as
  migration steps.
- The deprecation note of a NuGet package names the package its registry suggests instead.
- `report show --json` has four facts that only the text said before: `licenseChange`, the two licenses when an upgrade
  changes the license; `releasedAt`, when the new version came out; `manifestPaths`, the files that declare the package;
  and `freezeNote`, why a report is held back.

### Changed

- `npm install -g @odyscan/ody` gets the binary from the npm registry, in a package for your platform such as
  `@odyscan/ody-linux-x64`. Before, it downloaded the binary from GitHub, which failed on networks that only reach an
  internal npm mirror. No install script runs anymore.
- `ody` keeps up to 20,000 characters of a version's release notes, not 5,000, so reports lose fewer changes at the end
  of long notes.
- `ody scan` sends far fewer requests, with the same reports. It reads all of an npm package's versions from one
  document instead of one request per version, reads a NuGet package's version list once, looks up only the GitHub
  tags that exist, and downloads a changelog as big as Angular's once per scan.
- `ody scan` scans up to eight packages at once, and looks up eight versions of each at once. A scan of 15 old
  packages takes about a minute and a half, down from 16 minutes. The progress lines keep their shape, but a package's
  failure line may now come after the line of a package that started later. Each host gets at most 16 requests at once,
  and GitHub's API at most 800 a minute. When GitHub's limit is reached, as it soon is without a token, or a source fails
  partway through a scan, which versions get notes can differ between scans.
- A repeat `ody scan` reuses the release notes the last one found, so the same 15 packages take about 13 seconds. It
  still checks every package for new versions, deprecations, unlistings and advisories. Notes are looked up again
  after a week, for versions released in the last week, when a source could not be reached, and when the package's
  sources or ody itself changed. To look them all up again now, delete `.ody/ody.db`, then run `ody discover` and
  `ody scan`.

### Fixed

- For a NuGet package whose registry entry has an empty repository field, such as `Ardalis.Result`, ody uses the GitHub
  repository its project link names. Before, the lookup failed, so its reports missed what GitHub has about it.
- A NuGet version kept in an MSBuild property, such as `Version="$(AspNetVersion)"`, is read as the version the property
  holds. ody looks in the same file, then in the nearest `Directory.Packages.props` and `Directory.Build.props`. When it
  can't tell, as for a property set under a condition, the version is unknown. Before, the version was the property's
  name, so reports couldn't tell which changes apply.
- A NuGet package whose name is kept in an MSBuild property, such as `Include="$(JsonPackage)"`, is listed under its real
  name. When ody can't tell the name, as for `Include="@(SharedPackages)"`, it leaves the package out. Before,
  `ody discover` listed the expression itself as a package.
- NuGet package names that differ only in letter case, such as `Newtonsoft.Json` and `newtonsoft.json`, are one package,
  and its lock file version is found whatever the spelling. Before, `ody discover` listed each spelling and `ody scan`
  checked both. The list shows the spelling of the first file by path, or the one it showed before, so a package keeps
  its history and stays untracked if you chose that.
- An npm package that another one brings in is checked for advisories even when a direct dependency has the same name in
  another letter case and the same version, such as `jsonstream` next to `JSONStream`.
- When projects declare a package at different versions, `ody scan` checks each of them for security advisories. Before,
  without a lock file only one version was checked. An advisory on another declared version gets its own report, which
  names the files to edit. Run `ody discover` once to pick these versions up. The scan summary counts them with the
  transitive packages.
- A project's `VersionOverride` is read as its version, in place of the one in `Directory.Packages.props`. Before,
  ody ignored it, so that version was not checked for security advisories.
- An npm package that one `package.json` lists in two sections at different exact versions is checked for security
  advisories at both. Before, only the first was read.
- A security report on a transitive NuGet package stays when only the letter case of its name changes in the lock file.
  Before, `ody scan` counted it as a new report, and dropped it when the advisory check could not run, such as with
  `--no-enrichment`.
- When `ody discover` can't read a file, the package versions stored from it stay listed with that file as a source, and
  a package it gets from a private feed stays private. Before, another file that named the same version replaced both,
  and `ody scan` could then look the private name up in the public advisory database.
- When a lock file gets a package from a private feed, its other declared versions count as private too, so `ody scan`
  does not look them up in the public advisory database. The version ody tracks is still looked up when the project files
  that declare it use a public feed.
- `ody scan` skips a version longer than 256 characters and logs a warning. No known package has one that long.
- The help for `ody scan --no-enrichment` says that it also skips the security advisory checks.
- `report show --full` lists the migration guides, as the digest does. Before, the longer report left them out.
- When GitHub refuses to list a repository, such as at a rate limit, a report keeps the migration guide it had, and a
  major upgrade without one stays High. Before, the guide could disappear and the upgrade drop to Medium for a day.
  When GitHub rejects the token itself, such as an expired one, ody asks again without it.
- When GitHub answers 403 because the hourly quota is spent or requests come too fast, `scan` stops its changelog and
  migration guide lookups there until the limit resets, for an hour at most. Before, only a 429 stopped them.
- A package pinned to an exact version with a security advisory keeps its upgrade report. Before, the second `ody scan`
  removed it and left only the notice about the version in use. An advisory that is published later now also brings a
  hidden upgrade report into the list. A lost report comes back at the next scan that confirms the registry still offers
  the version.
- An open upgrade report states the advisories the last check found. Before, it kept an advisory that was withdrawn, with
  the severity it gave, until a newer version of the package came out, and a pinned package's report stayed in the list.
  A newly published advisory is added to it too, and counts as an updated report. When the check cannot run, such as
  with `--no-enrichment`, nothing changes. If the registry withdraws the last version to upgrade to while the check
  cannot run, the advisories move to a report on the version in use.
- A repeat `ody scan` no longer adds a report on the version in use that repeats the advisories of the open upgrade
  report. `report list` and `handoff` listed such a package twice. That report is now only for what the upgrade report
  does not say, such as a deprecated version, or an advisory on a package without an upgrade.
- A package pinned to an exact version with a security advisory also shows its deprecated or delisted notice. Before, the
  notice was hidden with a note that there was no advisory. `scan` now counts such a package as one security override.
- When a source of release notes fails for a few seconds, `ody scan` waits up to 10 seconds and then asks again, so
  versions keep their notes. Each source gets one such wait per package. Before, it asked again at once, and after two
  such versions it skipped the source for the rest of the scan. A package whose source stays down takes about 6 seconds
  longer.
- With the npm package, Ctrl+C no longer returns to the prompt while `ody` is still finishing, and `kill` on the `ody`
  command stops the program behind it too. Before, that program kept running.
- `install.ps1` removes its download when it is done, and fails when the installed `ody` does not run. Before, each run
  left the archive in the temp folder, and the script said `ody` was installed either way.

## [0.3.0] - 2026-12-24

### Breaking

- `show` in `ody handoff --json` can be null, when the package's name or the workspace's path is not safe to paste
  into a shell. A script that runs `show` must check for that first.

### Added

- A report whose upgrade crosses a major version shows the maintainers' migration guide for each major
  crossed, before the breaking changes: a file in the package's GitHub repository whose name ties it to the
  major, such as `docs/upgrading/version-16.md` or `13.0-Upgrade-Guide.md`. When none names a crossed major,
  a root `MIGRATION.md` or `UPGRADING.md` is shown. `report show --json` carries them as
  `digest.migrationGuides`. With a GitHub token, the repository's root and its `docs` folder are listed;
  without one, only the root names are tried. Packages that share a repository share one lookup, and a guide whose
  path names another of them is left out: `@tanstack/vue-query` shows the Vue guide, and
  `@tanstack/react-query` the React one. For this, the repository's `packages` folder is listed too, when a
  guide's path could name a package.
- Angular, ASP.NET Core, EF Core, .NET, Next.js, Vite, Storybook, ESLint, Prisma, NServiceBus and about 20 more
  packages show the guides on their docs sites, such as Angular's update guide. These come from a built-in list,
  so they need no token and no request; a major that is not on the list is looked up elsewhere. Anyone can add a
  guide: `CONTRIBUTING.md` says how. For Angular Material and the CDK, tick "Angular Material" on
  the update guide to see their steps.
- A migration or upgrade guide that a major's release notes link to is shown too, such as the ones on the React,
  Tailwind CSS and FluentValidation docs sites. It needs no request. The built-in list comes first, then these
  links, then the files in the repository.
- A GitHub release that only links to its notes, such as TypeScript's "release announcement", now gives the text of
  the linked page. A page that lists many versions, such as Cypress's or NUnit's, gives only the section of the
  version. When several releases link to one article, the first of them gets it. The page is read over HTTPS from
  public hosts only, with no credential.
- NuGet release notes that only point to a web page, such as xunit's, MySqlConnector's and NUnit's, now give what that
  page says about the version. A page about one release counts only for the version it names.
- A package whose link redirects to its GitHub repository, such as SkiaSharp's `go.microsoft.com` link, now gets that
  repository's releases and changelog. Only the package's most trusted link counts: its repository link, or its
  homepage when it has none.
- More changelog headings are read: `# 21.2.28` and `#### 13.6.1`, headings with words before the version such as
  `## NUnit 4.0.0` and `### Version 6.2.2`, `9.13.6 / 2026-12-15`, and one heading for several versions, such as
  `## 5.0.0 – 5.0.3` and `# 1.6.0, 1.6.1`.
- A GitHub release that covers several packages gives each package only the part that names it and its version, such as
  `S3 (4.1.100.2)` in an AWS SDK for .NET release or a package's block in an OpenTelemetry .NET release. `AWSSDK.S3`
  versions, whose releases carry other version numbers, now get notes this way. A release
  with the version's own tag is kept whole when no part names the package, or when it names no other package.
- "Notable Behavioral Changes" and headings that end in "breaking changes" are read as breaking changes. When such a
  section has subheadings and no list, each subheading is listed.
- `ody handoff` lists the migration guides of the open reports before its entries, each guide once with the
  packages it applies to. It shows the first 10 and names up to 3 packages for each; `handoff --json` carries
  them all as `migrationGuides`.
- In the shell, Tab after `report show` completes the packages that have a report, such as `npm:zod`.

### Changed

- On a terminal, `ody report show` and `ody handoff` print their Markdown styled for reading: headings and
  labels bold, commands and links in cyan, severities and advisory IDs in their colors, and no `#`, `**`,
  backticks or backslashes of ody's own. Text from release notes gets no style, and the notes in
  `report show --full` stay as written. Piped output, `--json`, `--no-color` and `NO_COLOR` still give the
  Markdown itself.
- In the shell, a command and its progress share one line with a spinner and the time it has run, such as
  `⠴ scan: [44/160] nuget Serilog · 1m12s`. Before, `scan` printed one line for each package there and
  showed no spinner. `ody scan` on a terminal shows the same spinner and time. Piped progress still has one
  line for each step.
- In the shell, text names a command as you type it there, without `ody`: hints such as `report list`, the
  progress line, the usage line in help and errors such as `scan: no ody workspace in …`. The handoff document
  keeps `ody`, since it is for an agent that runs outside the shell, and so do `--json` output and the log file.
- `ody report list` is sorted by severity, then newest first, in text and in `--json`. In text, a report on
  the version you run now shows `—` under To, where it repeated the version; Generated says how long ago,
  such as `3h ago`; the Status column appears only with `--all`; and a last line names the command that
  shows one report. `--json` keeps the timestamp and the status.
- The shell's status bar is erased when you enter a line, so the scrollback holds your commands and their
  output, not one bar for each command. `cd <path>` prints nothing, because the bar shows the new workspace.
- A package with a changelog in a folder named after it, such as `@aws-sdk/client-s3`, no longer lists the
  other packages' changes from the repository's releases and root changelog. The first release of a major version still
  reads both, since a package's own changelog may leave out that a change is breaking.

### Fixed

- Breaking changes are no longer missed when a version's best source, such as a one-line GitHub release, lists
  none: they are then taken from the next source that has some, such as its changelog. `express` 4 to 5 is now
  Critical and lists its breaking changes.
- A report is updated when a later scan can read release notes or migration guides that an earlier one could not, such
  as after `--no-enrichment` or a rate limit, or when the maintainers publish notes late. Before, it kept missing
  their breaking changes until a new version came out. A scan that reads less than the last one leaves the report as
  it is. `scan` prints how many reports it updated, and `scan --json` has the count as `summary.reportsUpdated`.
- Entries under a "Major Changes" heading, which changesets changelogs use, count as breaking changes.
- A major bump whose notes show no breaking change stays High when the report has a migration guide that names a
  major it crosses, such as `vue` 2 to 3 and `tailwindcss` 3 to 4. It was Medium. A guide that names no major does
  not count. It also stays High when the guide could not be looked up, such as offline or when GitHub refuses the
  request.
- Breaking changes that the maintainers list only in the notes of a major's prereleases are found again. When the
  first stable version of a major (below 1.0, of a minor) lists none, its prereleases' notes are read, and what they
  list is shown under the stable version with the prerelease's name, such as `(from 2.0.0-rc.3)`. `ua-parser-js`
  1 to 2 is Critical again. Prereleases stay out of the version list. At most the newest 50 are read, and reading
  stops after five in a row without notes. When their notes cannot be read, such as offline or when GitHub refuses
  the request, the major bump stays High.
- A breaking marker written as `[**BREAKING**]`, or after a package name in brackets such as `[jest-config]`, is no
  longer missed. `jest` 29 to 30 is Critical and lists its breaking changes.
- An entry that only removes documentation, tests, examples or repository files such as `.editorconfig` no longer
  counts as a breaking change. `cors` 2.8.5 to 2.8.6 lists none.
- "You must ..." and "Action required" entries listed under a breaking changes heading count as breaking changes,
  not as migration steps.
- A NuGet package whose release notes link to its whole changelog file no longer has the breaking changes of older
  versions listed for each new one, once the version's own section is found.
- In a changelog that uses `#` for minor versions and `##` for patches, a patch's notes no longer run on into the
  next minor's. `rxjs` 7.0.0 to 7.8.2 listed 60 breaking changes, nearly all of them 7.0.0's own; it lists 1.
- A version's notes no longer stop at a numbered subheading such as `### 2.5 Migration guide`, or at a version heading
  in a code block.
- A package link to one of GitHub's own pages, such as `github.com/topics/dotnet`, is no longer read as a repository.
- A command that `ody` suggests carries the `--path` you ran it with, such as `ody report show npm:zod --path ../other`,
  also in `ody handoff` and its `--json`. Without it, the suggestion read the current folder. In the shell, the handoff's
  commands name the workspace you moved to with `cd`. When no quoting keeps the path safe to paste, such as one with a `$`
  on Windows, `ody` shows no command and says why. A long suggestion is no longer broken over two lines.
- `ody` writes UTF-8, to the console and to a pipe or file, and puts the console's encoding back when it exits.
  On Windows an arrow such as the one in `1.0.0 → 2.0.0` printed as a wrong character, and the spinner fell
  back to ASCII.

### Security

- A crafted `pnpm-lock.yaml` or `yarn.lock` can no longer crash `ody discover`. YamlDotNet is updated to 18.1.2,
  which fixes [GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h).
- A crafted `pnpm-lock.yaml` or `yarn.lock` can no longer keep `ody discover` busy for minutes: a lock file with
  a mapping key that is a list, a mapping or an alias is skipped with a warning.
- `ody handoff` and `ody report show` no longer print a command for a package whose name a shell could run as code,
  such as `x; echo hi`. The name comes from the scanned repository, so a crafted one could run a command when a
  person or an agent pasted the line. They now say there is no command, also under "How to fix", and `show` in
  `handoff --json` is null. Such a package always keeps its own entry in the handoff. Run
  `ody skills install --force` to update the skills: `ody-apply` tells the agent to skip such a package.
- A carriage return in release notes can no longer overwrite the start of its line on a terminal in
  `ody report show --full`.

## [0.2.0] - 2026-12-21

### Breaking

- `ody discover --no-enrichment` is removed. `discover` no longer looks for release-note and changelog
  sources, so it returns as soon as it has printed its list; drop the flag from scripts.
- `report show` prints a digest by default: the advisories, then the breaking changes, deprecations and
  compatibility notes, each with the version that brought it, and counts for the rest. `--full` prints the
  whole report as before. `report show --json` carries a `digest` instead of `markdown`; `--full --json`
  keeps `markdown`.
- `ody handoff` prints an index instead of every report: one short entry per report, most urgent first, each
  with one line of why it matters and the `ody report show` command for its digest. It stays near 4k tokens;
  past that, upgrades with no advisory and no breaking change are named in one closing line. `handoff --json`
  drops each report's `markdown`; each row carries `advisories`, `breakingChanges`, `deprecations`,
  `compatibilityNotes` and `show`, `more` names the shrunk upgrades, and `document` holds the index.

### Added

- On a terminal, text output is colored: severities in `report list`, warnings, failures, `done` and "up to
  date" in `scan`, and errors on stderr, with counts, paths and progress dimmed. Only the 16 standard colors
  are used, so the terminal theme picks the shade. `--no-color` or `NO_COLOR` turns it off, in the REPL too
  (`ody --no-color`); piped output and `--json` are never colored. Table borders are dim, in the REPL as well.
- `report show` takes the package as an argument: `ody report show npm:aws-sdk`, or a bare name for every
  ecosystem.
- `scan` reads the changelog an npm package ships, through jsDelivr, for a version no other source has a
  changelog section or release for. `rxjs` 7.x now has notes, though its repository keeps no changelog on its
  default branch. Only packages from the public npm registry, read without a token, are looked up.
- When a version is older than every version in a repository's changelog, `scan` reads the file at that
  version's tag, `v1.2.3` or `1.2.3`, so a section later dropped from the default branch is still found.
- With a GitHub token, `scan` finds a repository's changelog by listing its files, one request per folder,
  instead of trying each changelog name in turn. Without a token it still tries the names, which costs no API
  quota.

### Changed

- `scan` no longer looks up the changelog sources of a package that had none on every run. It looks again a week
  later, or once `discover` sees a new version.
- When a host rate-limits the changelog source lookups (answers 429), `scan` sends it no more lookups for its
  `Retry-After`, kept between a minute and an hour (ten minutes when it gives none), and says once which host
  it was. The packages it held back are looked up on the next scan.
- A report lists stable versions only, unless the workspace runs a prerelease (its installed version is one, such
  as `2.0.0-rc.1`): betas and nightlies between the installed version and the target are left out, and their
  notes are no longer looked up. A `typescript` report from 5.7.3 to 7.0.2 listed 670 versions. Reports
  already written keep their versions until a scan writes them again.
- A version older than a repository's newest 100 GitHub releases is found on its older release pages, read
  once per repository, instead of by one request per tag spelling. Packages that share a repository, such as
  `@aws-sdk/*`, share those pages.
- A major version bump grades Medium when its release notes were read and show no breaking change. It stays
  High when the notes give migration steps, when a major release (`N.0.0` or its prereleases) has no notes,
  or when a crossed major's `N.0.0` is not in the report. Reports already written keep their grade until a
  scan writes them again.
- Below 1.0, a bump of the leftmost non-zero part (0.3 → 0.4, 0.0.3 → 0.0.4) may break, so it grades like a
  major bump: up to High, by the notes of its first release (`0.4.0`, `0.0.4`). A 0.x line in the report
  whose first release is missing keeps it High. A bump that stays on its line (0.3.1 → 0.3.2) stays Low.
- On a terminal, `ody scan` shows its progress on one line with a spinner that rewrites itself, and erases it
  before the summary. When stderr is piped, the progress lines stay as they were.
- `ody scan` looks up the release-note and changelog sources of every package before it checks for new
  versions, several at once and with no 30-second limit, and shows its progress. A package's lookup that fails
  is counted in one line, and the next scan tries it again.
- The `scan` table lists only the integrations that need action, worst first: a failed scan, an advisory, a
  known breaking change or a removed version. The rest are counted in one line each.
- The console shows progress and results, not logs. Each run writes its log to `.ody/logs/` (outside a
  repository, `~/.ody/logs/`) and keeps the last 10. A run that logged a warning or an error ends with one line
  that points to the file. `--verbose` still prints the log on stderr.
- A version without release notes no longer logs a warning. The scan summary counts those versions by reason
  and names the packages with the most; `scan --json` carries the same in `notesGaps`.
- A warning is logged once per run: the same rate limit or refused credential is not repeated per package.
- ody writes a `.gitignore` into `.ody/`, so git leaves the folder out.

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

[Unreleased]: https://github.com/odyscan/ody/compare/v0.4.0...HEAD
[0.4.0]: https://github.com/odyscan/ody/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/odyscan/ody/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/odyscan/ody/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/odyscan/ody/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/odyscan/ody/releases/tag/v0.1.0
