#!/usr/bin/env bash
# Text checks the build cannot make; CI runs this same script. Each pattern is tested on sample lines first, so an
# edit cannot quietly turn it off.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

failed=0
fail() { echo "checks: $*" >&2; failed=1; }

# pattern_samples <name> <grep -P flags> <pattern> <must-match samples...> -- <must-not-match samples...>
pattern_samples() {
  local name=$1 flags=$2 pattern=$3 line hit=1
  shift 3
  for line in "$@"; do
    if [[ $line == -- ]]; then hit=0; continue; fi
    if grep -q"$flags"P "$pattern" <<<"$line"; then
      [[ $hit == 1 ]] || { fail "$name pattern flags: $line"; return 1; }
    else
      [[ $hit == 0 ]] || { fail "$name pattern misses: $line"; return 1; }
    fi
  done
}

# Code and docs read on their own: no ADR or bare issue numbers. An issue is cited as odyscan/ody#N.
CITATION='\bADR[ _-]?\d+|(?<![\w"'\''&])#\d+\b'
# The samples are built at run time, so this file cites nothing and passes the commit audit itself.
n=12 adr=ADR
pattern_samples citation i "$CITATION" "// $adr $n" "// ${adr,,}-$n" "# see #$n" -- '"#111111"' "&#$n;" "foo#$n" "odyscan/ody#$n" &&
  {
    status=0
    git grep -niIP "$CITATION" -- . ':!*/Fixtures/*' || status=$?
    case $status in
      0) fail "citation: the lines above cite an ADR or a bare issue number. Say the reason in words, or cite odyscan/ody#N. Third-party text belongs under a Fixtures/ folder." ;;
      1) ;;
      *) fail "citation: git grep failed (exit $status)" ;;
    esac
  }

# A comment-ratchet count may only go down: a new entry, or a count above the base's, fails.
# CI checks out the PR merge commit, so its first parent is the base; locally the base is origin/main.
RATCHETS=(tests/Odyssey.OpenCli.Tests/Architecture/Baselines/{comments,xml-docs}.txt)
risen_counts() {
  awk -F'\t' 'NR == FNR { if (NF == 2) old[$1] = $2; next }
    NF == 2 && $2 + 0 > (($1 in old) ? old[$1] + 0 : 0) { print $1 }' "$1" "$2"
}
pattern_check_ratchet() {
  local out
  out=$(risen_counts <(printf 'same\t2\nfell\t3\nrose\t1\n') <(printf 'same\t2\nfell\t1\nrose\t2\nnew\t1\n') | paste -sd' ')
  [[ $out == 'rose new' ]] || { fail "comment-ratchet check flags '$out', expected 'rose new'"; return 1; }
}
if [[ -n ${GITHUB_BASE_REF:-} ]]; then base=$(git rev-parse -q --verify HEAD^1 || true); else base=$(git merge-base HEAD origin/main 2>/dev/null || true); fi
if [[ -z $base ]]; then
  if [[ -n ${CI:-} ]]; then fail "comment ratchet: no base commit (check out with fetch-depth: 2)"; else echo "checks: SKIPPED comment ratchet: no origin/main to compare with." >&2; fi
elif pattern_check_ratchet; then
  for ratchet in "${RATCHETS[@]}"; do
    git cat-file -e "$base:$ratchet" 2>/dev/null || continue
    risen=$(risen_counts <(git show "$base:$ratchet") "$ratchet" | paste -sd' ')
    [[ -z $risen ]] || fail "comment-ratchet: these counts rose or are new in $ratchet; cut the comments instead: $risen"
  done
fi

# Optional tools: a missing one is reported, never passed over silently.
if command -v lychee >/dev/null; then
  # Fixtures hold third-party text whose anchors point at pages that are not here.
  lychee --offline --include-fragments --no-progress --root-dir "$PWD" \
    --exclude-path node_modules --exclude-path Fixtures '**/*.md' || fail "broken relative links"
else
  echo "checks: SKIPPED relative links: lychee is not installed." >&2
fi
if command -v actionlint >/dev/null; then
  actionlint || fail "workflow lint"
else
  echo "checks: SKIPPED workflow lint: actionlint is not installed." >&2
fi

exit $failed
