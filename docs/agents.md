# Use ody with coding agents

ody finds the upgrades and writes the reports. A coding agent can then make the change: edit the
manifest, run the build and tests, and open a pull request. ody itself never edits your repository.

There are three ways to bring an agent in. Pick the one that fits how you work.

## Install the bundled skills

```bash
ody skills install
```

This writes three skills into `.agents/skills/` in the repository. A skill is a Markdown guide an agent
loads when a task matches it.

| Skill | What it teaches the agent |
|---|---|
| `ody-discover` | Run `ody discover` to find the dependencies, and run it again after a manifest changes. |
| `ody-scan` | Run `ody scan`, read the reports, and spot a scan that looks clean but is not, such as missing release notes or a withheld credential. |
| `ody-apply` | Get the brief from `ody handoff`, upgrade one dependency per pull request, check the build and tests, and run `discover` and `scan` again after the merge. |

![ody skills install writes ody-discover, ody-scan and ody-apply into .agents/skills](assets/ody-skills-install.png)

Agents that read skills from `.agents/skills/`, such as Codex, pick them up on their own. For an agent
that looks in another folder, such as Claude Code with `.claude/skills/`, copy or link the three folders
there.

A skill that is already in the folder is kept, so your own edits survive. `--force` overwrites them with
the version this ody ships. Commit the skills if the whole team uses agents. They are plain text.

With the skills installed, ask the agent in your own words: "check our dependencies for upgrades" or
"apply the commander upgrade".

## Hand off the reports

```bash
ody handoff
```

`ody handoff` puts the open reports into one Markdown document, most urgent first: reports with a
security advisory lead, then the rest by severity. Give the document to any agent, or paste it into a
chat. It works without the skills.

![ody handoff prints one Markdown document that starts with the number of open reports](assets/ody-handoff.png)

The handoff can hold internal package names, manifest paths and release notes from private feeds. Read
it first, and give it only to an agent your team allows for this repository.

Narrow it to what you want done now:

```bash
ody handoff -i commander        # one integration
ody handoff -e nuget            # one ecosystem
ody handoff --json              # reports and summary, plus the whole brief in document
```

`handoff` changes nothing, so run it as often as you like.

## Without skills

An agent that can run commands can use ody directly. Tell it to run the commands with `--json` and read
the result:

```bash
ody discover --json
ody scan --json
ody report list --json
ody report show -i commander --json
```

[Use ody in CI](ci.md#read-the-json) describes the JSON. Two fields matter most for an agent:

- `credentialDenials` in the `scan` result lists the feeds scanned without their credential. A scan
  that exits 0 can still have skipped packages on a private feed. See
  [security](security.md#the-trust-boundary).
- `parkedSources` lists the release-note sources the scan stopped asking, such as GitHub when its rate
  limit ran out. A report with no release notes is not proof that the release has none.
- `notesGaps` counts the versions left without release notes, by reason, with the packages that have the
  most.

`report show --json` gives each report a `digest`: the advisories, and the breaking changes, deprecations
and compatibility notes with the `version` that brought each. The `more…` counts say what was left out;
`report show --full --json` gives the whole report as `markdown`.

## After the upgrade

Once the change is merged, run `ody discover` and `ody scan` again. ody sees the new version, retires the
report and grades the next upgrade from there. There is no "mark as done" step.
