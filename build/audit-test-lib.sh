# Shared by the audit tests; sourced after `set -euo pipefail` with $audit set to the audit under test. Makes a
# scratch repo with an empty base commit, to plant violations in.

repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
cd "$repo"
git init -q
git config user.name t
git config user.email t@users.noreply.github.com
git commit -q --allow-empty -m base
base=$(git rev-parse HEAD)
failed=0

# expect <pass|fail> <text the output must hold> [--messages]: audits base..HEAD, then resets to base.
expect() {
  local want=$1 text=$2 out status=0
  shift 2
  out=$("$audit" "$@" "$base" HEAD 2>&1) || status=$?
  if [[ $want == pass && $status != 0 ]] || [[ $want == fail && ($status == 0 || $out != *"$text"*) ]]; then
    echo "FAIL: expected $want${text:+ on $text}: $(git log -1 --format=%s)"$'\n'"$out" >&2
    failed=1
  fi
  git reset -q --hard "$base"
  git clean -qfdx
}

# commit_line <file> <line> [message]
commit_line() {
  mkdir -p "$(dirname "$1")"
  echo "$2" >>"$1"
  git add -A
  git commit -q -m "${3:-add a line}"
}

finish() {
  if ((failed)); then exit 1; fi
  echo "$(basename "$audit" .sh): every planted violation fails"
}
