#!/usr/bin/env bash
# Download the native oracle archive from the GitHub release and unpack it.
# Works locally and in CI. Prints the unpacked directory path on stdout;
# all other messages go to stderr.
#
# Environment:
#   ORACLE_DEST   unpack directory (default: <repo root>/artifacts/oracle)
#   GH_REPO       GitHub repository (default: current git repo, via gh)
#
# Release fallback: the release named in oracle/versions.env is tried first.
# While it is not published yet, the previous release named by
# ORACLE_RELEASE_FALLBACK is used instead, so build.yml stays green between
# merging a new oracle version and publishing it with the oracle workflow.
# Once the new release exists it wins, with no change needed here.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

log() { echo "[oracle-fetch] $*" >&2; }
die() { echo "[oracle-fetch] ERROR: $*" >&2; exit 1; }

if [ -f "$REPO_ROOT/oracle/versions.env" ]; then
  # shellcheck disable=SC1091
  . "$REPO_ROOT/oracle/versions.env"
fi
RELEASE="${ORACLE_RELEASE:-oracle-5.5.5-r2}"
FALLBACK_RELEASE="${ORACLE_RELEASE_FALLBACK:-oracle-5.5.5-r1}"
ARCHIVE_NAME="${ORACLE_ARCHIVE_NAME:-oracle-linux-x64.tar.gz}"
DEST="${ORACLE_DEST:-$REPO_ROOT/artifacts/oracle}"

if [ -z "$DEST" ] || [ "$DEST" = "/" ]; then
  die "ORACLE_DEST must not be empty or /"
fi

command -v gh >/dev/null 2>&1 || die "gh (GitHub CLI) is required. Install it and run: gh auth login"
command -v tar >/dev/null 2>&1 || die "tar is required"

REPO_ARGS=()
if [ -n "${GH_REPO:-}" ]; then
  REPO_ARGS=(--repo "$GH_REPO")
fi

log "Release: $RELEASE, archive: $ARCHIVE_NAME"
log "Destination: $DEST"

if ! gh release view "$RELEASE" "${REPO_ARGS[@]}" >/dev/null 2>&1; then
  if [ -n "$FALLBACK_RELEASE" ] && [ "$FALLBACK_RELEASE" != "$RELEASE" ] &&
      gh release view "$FALLBACK_RELEASE" "${REPO_ARGS[@]}" >/dev/null 2>&1; then
    log "Release $RELEASE is not published yet; using $FALLBACK_RELEASE"
    RELEASE="$FALLBACK_RELEASE"
  else
    die "release $RELEASE not found. The oracle has not been published yet. Run the oracle workflow with workflow_dispatch on main to publish it, then try again."
  fi
fi

TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

log "Downloading $ARCHIVE_NAME from release $RELEASE"
gh release download "$RELEASE" --pattern "$ARCHIVE_NAME" "${REPO_ARGS[@]}" --dir "$TMP_DIR"

log "Unpacking to $DEST"
rm -rf "$DEST"
mkdir -p "$DEST"
tar -xzf "$TMP_DIR/$ARCHIVE_NAME" -C "$DEST"

[ -x "$DEST/bin/tesseract" ] || die "tesseract binary not found in $DEST after unpack"

log "Oracle ready: $DEST/bin/tesseract"
# Print only the path on stdout so callers can capture it:
#   ORACLE_DIR=$(tools/oracle/fetch.sh)
echo "$DEST"
