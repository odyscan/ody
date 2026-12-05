# Shared by the commit audits; sourced after `set -euo pipefail`, with the audit's arguments:
#   [--messages] <base> <head>
# Each check calls fail; the audit ends with `exit $failed`.

cd "$(git rev-parse --show-toplevel)"
audit_name=$(basename "$0" .sh)

messages=0
if [[ ${1:-} == --messages ]]; then messages=1; shift; fi
(($# == 2)) || { echo "usage: $audit_name.sh [--messages] <base> <head>" >&2; exit 2; }
base=$1 head=$2
for rev in "$base" "$head"; do
  git rev-parse -q --verify "$rev^{commit}" >/dev/null || { echo "$audit_name: no commit $rev" >&2; exit 2; }
done

failed=0
fail() { echo "$audit_name: $*" >&2; failed=1; }

# The commits in range, oldest first, empty ones included: a message and an email are published too.
audit_commits() { git rev-list --reverse --no-merges "$base..$head"; }

# A merge commit shows no diff of its own, so a per-commit audit cannot see what it brings in.
audit_no_merges() {
  local merges
  merges=$(git rev-list --merges "$base..$head")
  [[ -z $merges ]] || fail "merge commits hide changes from a per-commit audit; rebase instead:"$'\n'"$merges"
}

# audit_text <commit> <pathspec>...: the paths the commit adds, then the lines it adds, each line starting with
# "+". Binary files and files marked -diff come out as text too.
audit_text() {
  local commit=$1
  shift
  git diff-tree -r --root --no-commit-id --no-renames --diff-filter=A --name-only "$commit" -- "$@" |
    sed 's/^/+/' || return
  git show --format= --text --no-textconv --no-ext-diff --no-color --unified=0 --src-prefix=a/ --dst-prefix=b/ \
    "$commit" -- "$@" | awk '/^diff --git / { body = 0; next } /^@@/ { body = 1; next } body && /^\+/' | tr -d '\0'
}

# audit_grep <commit> <where> <rule> <pattern> <text>: fails on any line of the text the pattern matches.
audit_grep() {
  local hits status=0
  hits=$(LC_ALL=C grep -aP -- "$4" <<<"$5") || status=$?
  case $status in
    0) fail "${1:0:9} $2: $3:"$'\n'"$hits" ;;
    1) ;;
    *) fail "${1:0:9} $2: $3: grep failed (exit $status)" ;;
  esac
}
