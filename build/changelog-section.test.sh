#!/usr/bin/env bash
# Checks that changelog-section.sh prints one version's section and fails when the version has none.
set -euo pipefail
script=$(realpath "$(dirname "$0")/changelog-section.sh")
changelog=$(mktemp)
trap 'rm -f "$changelog"' EXIT
failed=0

cat >"$changelog" <<'EOF'
# Changelog

## [Unreleased]

- next

## [1.1.0] - 2026-02-01

### Fixed

- second

## [1.0.0] - 2026-01-01

- first

[1.1.0]: https://example.com/1.1.0
EOF

# expect <version> <expected output, or "fail">
expect() {
  local out status=0
  out=$("$script" "$1" "$changelog" 2>/dev/null) || status=$?
  if [[ $2 == fail ]]; then
    ((status != 0)) || { echo "FAIL: $1: expected a failure, got:"$'\n'"$out" >&2; failed=1; }
  elif ((status != 0)) || [[ $out != "$2" ]]; then
    echo "FAIL: $1: expected:"$'\n'"$2"$'\n'"got (exit $status):"$'\n'"$out" >&2
    failed=1
  fi
}

expect 1.1.0 $'### Fixed\n\n- second'
expect 1.0.0 '- first'
expect 1.1 fail
expect 2.0.0 fail

exit $failed
