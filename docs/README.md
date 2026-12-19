# ody docs

`ody` finds the NuGet and npm packages a repository uses, checks for new versions, and writes a change report
for each upgrade: the release notes, the breaking changes and the security advisories between your version
and the new one. It runs on your machine, with no account. Your code never leaves the machine.

Run commands one at a time, as scripts and CI do, or type bare `ody` to open the interactive shell: the
same commands, with completion and highlighting. See [the quickstart](quickstart.md#use-the-interactive-shell).

![The ody interactive shell: the ody logo and version, then report list showing three Critical reports for express, commander and chalk](assets/ody-shell.png)

```mermaid
flowchart LR
    A["Manifests and<br>lock files"] -->|ody discover| B[("Store<br>in .ody/")]
    B -->|ody scan| C["NuGet and npm<br>registries"]
    C --> D["Release notes, changelogs,<br>OSV advisories"]
    D --> E["One report<br>per upgrade"]
    E -->|ody handoff| F["You or a<br>coding agent"]
```

| Page | What it covers |
|---|---|
| [Install](install.md) | Every install channel, checking the download, updating and uninstalling |
| [Quickstart](quickstart.md) | Your first scan and report |
| [Commands](commands.md) | Every command, option and exit code |
| [Use ody in CI](ci.md) | Scanning on a schedule, failing a build, private feeds, the JSON output |
| [Use ody with coding agents](agents.md) | The bundled skills, the handoff document, and driving ody from an agent |
| [Reference](reference.md) | The files ody reads and writes, and its environment variables |
| [Security](security.md) | What ody trusts, what it sends, and what it never does |
| [Roadmap](roadmap.md) | What is released, being built and planned |
