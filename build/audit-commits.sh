#!/usr/bin/env bash
# Audits each commit headed for this public repo on its own, since a push publishes every commit, not only the
# last: a detail one commit adds is public even when a later commit removes it.
#   usage: audit-commits.sh [--messages] <base> <head>
# For each commit in <base>..<head>: the paths and lines it adds, its message with
# --messages, and secrets through gitleaks. Third-party text under a Fixtures/ folder may cite issue and ADR
# numbers, and so may the content of a real PNG in docs/assets/, whose compressed bytes match those rules by
# chance.
set -euo pipefail
source "$(dirname "$0")/audit-lib.sh"

# name<TAB>pattern<TAB>scope; scope "prose" skips Fixtures/ and the content of docs_images.
RULES=(
  'adr-citation	(?i)\badrs?[\s/_#-]*\d+	prose'
  'bare-issue	(?<![\w"'\''&/])#\d+\b	prose'
  'session-link	(?i)claude\.ai/code	all'
  'private-repo	(?i)odyscan/odys{2}ey\b	all'
  'gitleaks-allow	(?i)gitleaks:(?=allow)allow	all'
)

# docs_images <commit>: the files the commit adds or changes directly in docs/assets/ whose name ends in .png
# (case-sensitive) and whose content starts with the PNG signature.
docs_images() {
  local file
  git diff-tree -r --root --no-commit-id --no-renames --diff-filter=AM --name-only "$1" -- ':(glob)docs/assets/*.png' |
    while IFS= read -r file; do
      if [[ $(git cat-file blob "$1:$file" | head -c 4) == $'\x89PNG' ]]; then echo "$file"; fi
    done
}

audit_no_merges
commits=$(audit_commits)
for commit in $commits; do
  all=$(audit_text "$commit")
  mapfile -t images < <(docs_images "$commit")
  prose=$(audit_text "$commit" ':!*/Fixtures/*' "${images[@]/#/:(exclude,literal)}")
  if ((${#images[@]})); then prose+=$'\n'$(printf '+%s\n' "${images[@]}"); fi
  message=$(git log -1 --format=%B "$commit")
  for rule in "${RULES[@]}"; do
    IFS=$'\t' read -r name pattern scope <<<"$rule"
    if [[ $scope == prose ]]; then text=$prose; else text=$all; fi
    audit_grep "$commit" added "$name" "$pattern" "$text"
    if ((messages)); then audit_grep "$commit" message "$name" "$pattern" "$message"; fi
  done
done

# gitleaks reads these from the checkout, so a commit could allow its own secrets.
for file in .gitleaks.toml .gitleaksignore; do
  [[ ! -e $file ]] || fail "$file would let a commit allow its own secrets; remove it"
done
if command -v gitleaks >/dev/null; then
  env -u GITLEAKS_CONFIG gitleaks git --no-banner --redact \
    --log-opts="--text --no-textconv $base..$head" . || fail "gitleaks found a secret"
else
  fail "gitleaks is not installed, so secrets are unchecked (pacman -S gitleaks, or its GitHub release)."
fi

exit $failed
