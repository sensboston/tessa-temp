#!/usr/bin/env bash
# Fetch and verify the pinned test corpus. Prints the corpus directory on stdout.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
MANIFEST="${CORPUS_MANIFEST:-$REPO_ROOT/corpus/manifest.tsv}"
VERSIONS="$REPO_ROOT/corpus/versions.env"
DEST="${CORPUS_DEST:-$REPO_ROOT/artifacts/corpus}"

log() { echo "[corpus-fetch] $*" >&2; }
die() { log "ERROR: $*"; exit 1; }

[[ -f "$MANIFEST" ]] || die "manifest not found: $MANIFEST"
[[ -f "$VERSIONS" ]] || die "versions file not found: $VERSIONS"
[[ -n "$DEST" && "$DEST" != "/" ]] || die "CORPUS_DEST must not be empty or /"
if [[ "$DEST" != /* ]]; then
  DEST="$REPO_ROOT/$DEST"
fi

# shellcheck disable=SC1090
. "$VERSIONS"
: "${TESSDATA_FAST_COMMIT:?TESSDATA_FAST_COMMIT is required}"
: "${TESSDATA_BEST_COMMIT:?TESSDATA_BEST_COMMIT is required}"
: "${TEST_COMMIT:?TEST_COMMIT is required}"

command -v curl >/dev/null 2>&1 || die "curl is required"
mkdir -p "$DEST"

sha256_of() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{print $1}'
  elif command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$1" | awk '{print $1}'
  elif command -v openssl >/dev/null 2>&1; then
    openssl dgst -sha256 "$1" | awk '{print $NF}'
  else
    die "sha256sum, shasum, or openssl is required"
  fi
}

file_size() {
  wc -c < "$1" | tr -d '[:space:]'
}

is_pinned_url() {
  local url="$1"
  case "$url" in
    "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/$TESSDATA_FAST_COMMIT/"*) return 0 ;;
    "https://raw.githubusercontent.com/tesseract-ocr/tessdata_best/$TESSDATA_BEST_COMMIT/"*) return 0 ;;
    "https://raw.githubusercontent.com/tesseract-ocr/test/$TEST_COMMIT/"*) return 0 ;;
    *) return 1 ;;
  esac
}

download_raw() {
  local url="$1"
  local output="$2"
  if curl --fail --silent --show-error --location \
      --connect-timeout 20 --max-time 600 --retry 2 --retry-delay 1 \
      --output "$output" "$url"; then
    return 0
  fi

  rm -f "$output"

  # Use GitHub's raw contents endpoint when raw.githubusercontent.com is unavailable.
  # The manifest still records and pins the canonical raw URL.
  if [[ "$url" =~ ^https://raw\.githubusercontent\.com/([^/]+)/([^/]+)/([0-9a-f]{40})/(.+)$ ]]; then
    local owner="${BASH_REMATCH[1]}"
    local repo="${BASH_REMATCH[2]}"
    local commit="${BASH_REMATCH[3]}"
    local path="${BASH_REMATCH[4]}"
    local endpoint="repos/$owner/$repo/contents/$path?ref=$commit"
    if command -v gh >/dev/null 2>&1; then
      if gh api -H 'Accept: application/vnd.github.raw' "$endpoint" > "$output"; then
        return 0
      fi
      rm -f "$output"
    fi
    if curl --fail --silent --show-error --location \
        --connect-timeout 20 --max-time 600 \
        --header 'Accept: application/vnd.github.raw' \
        --output "$output" "https://api.github.com/$endpoint"; then
      return 0
    fi
  fi

  rm -f "$output"
  return 1
}

header="$(head -n 1 "$MANIFEST")"
expected_header=$'path\turl\tsha256\tsize\tlicense\tset'
[[ "$header" == "$expected_header" ]] || die "unexpected manifest header"

count=0
downloaded=0
cached=0
while IFS=$'\t' read -r relative_path url expected_sha expected_size license set_name extra; do
  [[ -n "$relative_path" ]] || continue
  [[ "$relative_path" == \#* ]] && continue
  [[ -z "${extra:-}" ]] || die "too many fields for $relative_path"
  [[ -n "$url" && -n "$license" ]] || die "missing URL or license for $relative_path"
  [[ "$expected_sha" =~ ^[0-9a-f]{64}$ ]] || die "invalid SHA-256 for $relative_path"
  [[ "$expected_size" =~ ^[0-9]+$ ]] || die "invalid size for $relative_path"
  case "$set_name" in models|blocks|pages) ;; *) die "invalid set '$set_name' for $relative_path" ;; esac
  is_pinned_url "$url" || die "URL is not pinned to corpus/versions.env for $relative_path: $url"
  case "/$relative_path/" in
    *"/../"*|*"/./"*|*"//"*) die "unsafe corpus path: $relative_path" ;;
  esac
  [[ "$relative_path" != /* && "$relative_path" != *\\* ]] || die "unsafe corpus path: $relative_path"

  target="$DEST/$relative_path"
  mkdir -p "$(dirname "$target")"
  count=$((count + 1))

  if [[ -f "$target" ]]; then
    actual_sha="$(sha256_of "$target")"
    actual_size="$(file_size "$target")"
    if [[ "$actual_sha" == "$expected_sha" && "$actual_size" == "$expected_size" ]]; then
      log "Verified (cached): $relative_path ($actual_size bytes)"
      cached=$((cached + 1))
      continue
    fi
    log "Refreshing invalid file: $relative_path"
  fi

  temporary="$(mktemp "$target.tmp.XXXXXX")"
  if ! download_raw "$url" "$temporary"; then
    rm -f "$temporary"
    die "download failed for $relative_path ($url)"
  fi

  actual_sha="$(sha256_of "$temporary")"
  if [[ "$actual_sha" != "$expected_sha" ]]; then
    rm -f "$temporary"
    die "SHA-256 mismatch for $relative_path: expected $expected_sha, got $actual_sha"
  fi
  actual_size="$(file_size "$temporary")"
  if [[ "$actual_size" != "$expected_size" ]]; then
    rm -f "$temporary"
    die "size mismatch for $relative_path: expected $expected_size bytes, got $actual_size"
  fi

  mv "$temporary" "$target"
  log "Downloaded and verified: $relative_path ($actual_size bytes)"
  downloaded=$((downloaded + 1))
done < <(tail -n +2 "$MANIFEST")

[[ "$count" -gt 0 ]] || die "manifest has no entries"
log "Verified $count files: $downloaded downloaded, $cached already valid"
printf '%s\n' "$DEST"
