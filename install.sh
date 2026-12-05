#!/usr/bin/env bash
#
# Installs the Odyssey CLI (`ody`): downloads the binary for this OS and
# architecture from the latest GitHub release, checks its SHA-256 and puts it on PATH.
#
# Environment overrides:
#   ODY_VERSION          pin a version (default: latest v* release)
#   ODY_REPO             GitHub <owner>/<repo>  (default: odyscan/ody)
#   ODY_RELEASE_PREFIX   release tag prefix     (default: v)
#   ODY_INSTALL_DIR      install directory      (default: ~/.ody/bin)
set -euo pipefail

REPO="${ODY_REPO:-odyscan/ody}"
PREFIX="${ODY_RELEASE_PREFIX:-v}"
VERSION="${ODY_VERSION:-}"
INSTALL_DIR="${ODY_INSTALL_DIR:-$HOME/.ody/bin}"

err() { printf 'ody installer: %s\n' "$1" >&2; exit 1; }

command -v curl > /dev/null || err 'curl is required'
command -v tar > /dev/null || err 'tar is required'

case "$(uname -s)" in
  Linux*)  OS=linux ;;
  Darwin*) OS=osx ;;
  *) err "unsupported OS '$(uname -s)' — on Windows use install.ps1" ;;
esac

case "$(uname -m)" in
  x86_64 | amd64)  ARCH=x64 ;;
  aarch64 | arm64) ARCH=arm64 ;;
  *) err "unsupported architecture '$(uname -m)'" ;;
esac

if [ -z "$VERSION" ]; then
  # Other projects release from this repo too, so "latest" may not carry our
  # prefix. Then take the first prefixed tag from the newest-first listing.
  latest_tag="$(
    curl -fsSL "https://api.github.com/repos/$REPO/releases/latest" |
      grep -oE '"tag_name": *"[^"]*"' | sed 's/.*: *"//;s/"$//' || true
  )"
  if [ -z "$latest_tag" ] || [ "${latest_tag#"$PREFIX"}" = "$latest_tag" ]; then
    latest_tag="$(
      curl -fsSL "https://api.github.com/repos/$REPO/releases?per_page=100" |
        grep -oE '"tag_name": *"[^"]*"' | sed 's/.*: *"//;s/"$//' |
        grep "^$PREFIX" | sed -n '1p' || true
    )"
  fi
  [ -n "$latest_tag" ] || err "no release tagged '$PREFIX*' found in $REPO"
  VERSION="${latest_tag#"$PREFIX"}"
fi

TAG="$PREFIX$VERSION"
ASSET="ody-$OS-$ARCH.tar.gz"
BASE="https://github.com/$REPO/releases/download/$TAG"

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

printf '==> installing ody %s (%s-%s)\n' "$VERSION" "$OS" "$ARCH"

curl -fsSL -o "$TMP/$ASSET" "$BASE/$ASSET" ||
  err "download failed: $BASE/$ASSET"
curl -fsSL -o "$TMP/$ASSET.sha256" "$BASE/$ASSET.sha256" ||
  err "download failed: $BASE/$ASSET.sha256"

expected="$(awk '{print $1}' "$TMP/$ASSET.sha256")"
if command -v sha256sum > /dev/null; then
  actual="$(sha256sum "$TMP/$ASSET" | awk '{print $1}')"
elif command -v shasum > /dev/null; then
  actual="$(shasum -a 256 "$TMP/$ASSET" | awk '{print $1}')"
else
  err 'sha256sum or shasum is required'
fi
[ "$actual" = "$expected" ] || err "checksum mismatch: expected $expected, got $actual"

tar -xzf "$TMP/$ASSET" -C "$TMP"
[ -f "$TMP/ody" ] || err "archive did not contain an 'ody' binary"

mkdir -p "$INSTALL_DIR"
mv -f "$TMP/ody" "$INSTALL_DIR/ody"
chmod 755 "$INSTALL_DIR/ody"

case ":$PATH:" in
  *":$INSTALL_DIR:"*) ;;
  *)
    case "$(basename "${SHELL:-/bin/sh}")" in
      zsh)  RC_FILE="$HOME/.zshrc" ;;
      bash) RC_FILE="$HOME/.bashrc" ;;
      *)    RC_FILE="$HOME/.profile" ;;
    esac
    PATH_LINE="export PATH=\"$INSTALL_DIR:\$PATH\" # added by ody installer"
    if ! grep -qsF "$PATH_LINE" "$RC_FILE"; then
      printf '\n%s\n' "$PATH_LINE" >> "$RC_FILE"
    fi
    printf '==> added %s to PATH via %s\n' "$INSTALL_DIR" "$RC_FILE"
    printf '    open a new shell, or run: export PATH="%s:$PATH"\n' "$INSTALL_DIR"
    ;;
esac

"$INSTALL_DIR/ody" --version
printf '==> ody %s installed to %s/ody\n' "$VERSION" "$INSTALL_DIR"
