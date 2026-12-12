#!/usr/bin/env bash
# Audits each commit headed for this public repo on its own, since a push publishes every commit, not only the
# last: a detail one commit adds is public even when a later commit removes it.
#   usage: audit-commits.sh [--messages] <base> <head>
# For each commit in <base>..<head>: the paths and lines it adds, its message with
# --messages, and secrets through gitleaks. Third-party text under a Fixtures/ folder may cite issue and ADR
# numbers, and so may the PNGs in docs/assets/, whose compressed bytes match those rules by chance.
set -euo pipefail
source "$(dirname "$0")/audit-lib.sh"

# name<TAB>pattern<TAB>scope; scope "prose" skips Fixtures/ and docs/assets/*.png.
RULES=(
  'adr-citation	(?i)\badrs?[\s/_#-]*\d+	prose'
  'bare-issue	(?<![\w"'\''&/])#\d+\b	prose'
  'session-link	(?i)claude\.ai/code	all'
  'private-repo	(?i)odyscan/odys{2}ey\b	all'
  'gitleaks-allow	(?i)gitleaks:(?=allow)allow	all'
)

audit_no_merges
commits=$(audit_commits)
for commit in $commits; do
  all=$(audit_text "$commit")
  prose=$(audit_text "$commit" ':!*/Fixtures/*' ':!docs/assets/*.png')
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
