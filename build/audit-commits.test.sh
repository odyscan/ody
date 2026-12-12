#!/usr/bin/env bash
# Plants each violation audit-commits.sh looks for in a scratch repo and expects the audit to fail on it. Each
# violation is built at run time, so this file holds none and passes the audit itself.
set -euo pipefail
audit=$(realpath "$(dirname "$0")/audit-commits.sh")
source "$(dirname "$0")/audit-test-lib.sh"
n=12 adr=ADR host=claude.ai repo=odyscan/odys gl=gitleaks

commit_line a.cs 'var color = "#111111"; // see odyscan/ody#12' && expect pass ''

commit_line a.cs "// $adr $n says so" && expect fail adr-citation
commit_line a.cs "// see docs/adrs/$n-x.md" && expect fail adr-citation
commit_line a.cs "// https://$host/code/session_01ABC" && expect fail session-link
commit_line a.cs "// https://${host^^}/code/x" && expect fail session-link
commit_line a.cs "// see https://github.com/${repo}sey/issues/1" && expect fail private-repo
commit_line a.cs "// fixes #$n" && expect fail bare-issue
commit_line a.cs "var token = 1; // $gl:allow" && expect fail gitleaks-allow

# Third-party text may cite numbers, but nothing else.
commit_line t/Fixtures/CHANGELOG.md "- fixed #$n, see $adr $n" && expect pass ''
commit_line t/Fixtures/CHANGELOG.md "- https://$host/code/x" && expect fail session-link

# Paths, renames, binary files and files marked -diff.
commit_line "docs/adrs/$n-x.md" ok && expect fail adr-citation
commit_line clean.md ok && git mv clean.md "$adr-$n.md" && git commit -qm rename && expect fail adr-citation
printf 'x\0y %s %s\n' "$adr" "$n" >b.bin && git add b.bin && git commit -qm binary && expect fail adr-citation
echo '*.txt -diff' >.gitattributes && commit_line c.txt "$adr $n" && expect fail adr-citation

# The content of a real PNG in docs/assets/ skips the number rules; its name and every other rule still apply.
png() { mkdir -p "$(dirname "$1")" && printf '\x89PNG\r\n\x1a\n\0 %s\n' "$2" >"$1" && git add -A && git commit -qm png; }
png docs/assets/a.png "#$n $adr $n" && expect pass ''
png docs/assets/a.png "https://$host/code/x" && expect fail session-link
png docs/assets/a.png "${repo}sey" && expect fail private-repo
png "docs/assets/$adr-$n.png" ok && expect fail adr-citation
png docs/assets/sub/a.png "$adr $n" && expect fail adr-citation
png docs/assets/a.PNG "#$n" && expect fail bare-issue
png docs/a.png "#$n" && expect fail bare-issue
png docs/assets/a.bin "$adr $n" && expect fail adr-citation
commit_line docs/assets/a.png "#$n" && expect fail bare-issue
commit_line t/Fixtures/a.md "#$n" && mkdir -p docs/assets && git mv t/Fixtures/a.md docs/assets/a.png &&
  git commit -qm rename && expect fail bare-issue

# A later commit that takes a violation out still leaves it in the pushed history.
commit_line a.cs "// fixes #$n" && git rm -q a.cs && git commit -qm remove && expect fail bare-issue


commit_line a.cs ok "fix: closes #$n" && expect pass ''
commit_line a.cs ok "fix: closes #$n" && expect fail bare-issue --messages
commit_line a.cs ok "fix: see https://$host/code/x" && expect fail session-link --messages
commit_line a.cs ok "fix: closes odyscan/ody#$n" && expect pass '' --messages
git commit -q --allow-empty -m "chore: closes #$n" && expect fail bare-issue --messages

commit_line config.json "{\"token\": \"ghp_$(head -c 64 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 36)\"}" &&
  expect fail "gitleaks found a secret"
commit_line .gitleaksignore x && expect fail ".gitleaksignore would let"

# Merging with -s ours keeps the tree as main had it; the side branch's commit is still audited.
git checkout -q -b side && commit_line b.cs "// fixes #$n" && git checkout -q - && commit_line a.cs ok &&
  git merge -q -s ours --no-edit side && expect fail bare-issue
git branch -q -D side
git checkout -q -b side && commit_line b.cs ok && git checkout -q - && commit_line a.cs ok &&
  git merge -q --no-edit side && expect fail 'merge commits'

finish
