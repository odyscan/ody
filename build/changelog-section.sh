#!/usr/bin/env bash
# Prints the body of one version's section in a Keep a Changelog file, for the release notes.
#   usage: changelog-section.sh <version> <changelog>
# Fails when the version has no section, so a release cannot ship without its changelog entry.
set -euo pipefail
(($# == 2)) || { echo "usage: changelog-section.sh <version> <changelog>" >&2; exit 2; }
version=$1 changelog=$2

section=$(awk -v header="## [$version]" '
  /^## \[/ { in_section = index($0, header) == 1; next }
  /^\[[^]]+\]: / { next }
  in_section { print }
' "$changelog" | sed -e '/./,$!d' | tac | sed -e '/./,$!d' | tac)

[[ -n $section ]] || { echo "changelog-section: $changelog has no section for $version" >&2; exit 1; }
printf '%s\n' "$section"
