#!/usr/bin/env bash
# Build the native Tesseract oracle and pack it into oracle-linux-x64.tar.gz.
# See docs/ORACLE.md for what is built and why.
#
# Environment:
#   COVERAGE=1        build with --coverage -O0 (for M0.12, not published)
#   ORACLE_WORK_DIR   work directory (default: ./oracle-build)
#   ORACLE_ARCHIVE    output archive path (default: ./oracle-linux-x64.tar.gz)
#   CMAKE_GENERATOR   CMake generator (default: Ninja if present, else Make)
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
. "$SCRIPT_DIR/versions.env"

COVERAGE="${COVERAGE:-0}"
WORK_DIR="${ORACLE_WORK_DIR:-./oracle-build}"
ARCHIVE="${ORACLE_ARCHIVE:-./oracle-linux-x64.tar.gz}"
PREFIX="$WORK_DIR/prefix"
LEPT_SRC="$WORK_DIR/leptonica-src"
LEPT_BUILD="$WORK_DIR/leptonica-build"
TESS_SRC="$WORK_DIR/tesseract-src"
TESS_BUILD="$WORK_DIR/tesseract-build"

log() { echo "[oracle-build] $*"; }
die() { echo "[oracle-build] ERROR: $*" >&2; exit 1; }

case "$COVERAGE" in
  0|1) ;;
  *) die "COVERAGE must be 0 or 1, got: $COVERAGE" ;;
esac

if [ -z "$WORK_DIR" ] || [ "$WORK_DIR" = "/" ]; then
  die "ORACLE_WORK_DIR must not be empty or /"
fi

if [ -n "${CMAKE_GENERATOR:-}" ]; then
  GENERATOR="$CMAKE_GENERATOR"
elif command -v ninja >/dev/null 2>&1; then
  GENERATOR="Ninja"
else
  GENERATOR="Unix Makefiles"
fi

if [ "$COVERAGE" = "1" ]; then
  OPT_FLAGS="--coverage -O0"
  LINK_FLAGS="--coverage"
else
  OPT_FLAGS="-O2"
  LINK_FLAGS=""
fi
C_FLAGS="$OPT_FLAGS -ffp-contract=off"
CXX_FLAGS="$OPT_FLAGS -ffp-contract=off"
RELEASE_FLAGS="$OPT_FLAGS -DNDEBUG"

log "Leptonica $LEPTONICA_TAG ($LEPTONICA_COMMIT)"
log "Tesseract $TESSERACT_TAG ($TESSERACT_COMMIT)"
log "Release: $ORACLE_RELEASE, archive: $ARCHIVE"
log "Work dir: $WORK_DIR, generator: $GENERATOR, COVERAGE: $COVERAGE"
log "C flags: $C_FLAGS"
log "CXX flags: $CXX_FLAGS"

command -v git >/dev/null 2>&1 || die "git is required"
command -v cmake >/dev/null 2>&1 || die "cmake is required"
command -v "${CC:-cc}" >/dev/null 2>&1 || die "C compiler not found"
command -v "${CXX:-c++}" >/dev/null 2>&1 || die "C++ compiler not found"

clone_pinned() {
  # $1 repo, $2 tag, $3 commit, $4 dest, $5 name
  log "Cloning $5 ($2) from $1"
  git clone --depth 1 --branch "$2" "$1" "$4"
  local actual
  actual="$(git -C "$4" rev-parse HEAD)"
  if [ "$actual" != "$3" ]; then
    die "$5 commit mismatch for tag $2: expected $3, got $actual"
  fi
  log "$5 verified at $actual"
}

log "Cleaning work dir $WORK_DIR"
rm -rf "$WORK_DIR"
mkdir -p "$WORK_DIR"

clone_pinned "$LEPTONICA_REPO" "$LEPTONICA_TAG" "$LEPTONICA_COMMIT" "$LEPT_SRC" "Leptonica"
clone_pinned "$TESSERACT_REPO" "$TESSERACT_TAG" "$TESSERACT_COMMIT" "$TESS_SRC" "Tesseract"

# Upstream compiles src/arch/dotproduct.cpp with -O3 -ffast-math (see
# DOTPRODUCT_FLAGS in CMakeLists.txt). -ffast-math implies
# -ffp-contract=fast, so the compiler would fuse multiply-add on its own
# and the scalar dot product would not match the managed reference
# (ARCHITECTURE.md section 6). Replace it with -ffp-contract=off so the
# oracle flag wins for every file, including dotproduct.cpp.
log "Patching Tesseract CMakeLists.txt (dotproduct -ffast-math)"
if ! grep -q -- "-ffast-math" "$TESS_SRC/CMakeLists.txt"; then
  die "expected -ffast-math in Tesseract CMakeLists.txt not found; upstream changed, review the patch"
fi
sed -i 's/-O3 -ffast-math/-O3 -ffp-contract=off/' "$TESS_SRC/CMakeLists.txt"
if grep -q -- "-ffast-math" "$TESS_SRC/CMakeLists.txt"; then
  die "patch failed: -ffast-math still present in Tesseract CMakeLists.txt"
fi
grep -n "DOTPRODUCT_FLAGS" "$TESS_SRC/CMakeLists.txt" | head -5 || true

COMMON_CMAKE=(
  -DCMAKE_BUILD_TYPE=Release
  -DCMAKE_INSTALL_PREFIX="$PREFIX"
  -DCMAKE_INSTALL_LIBDIR=lib
  -DCMAKE_INSTALL_BINDIR=bin
  -DCMAKE_INSTALL_INCLUDEDIR=include
  -DCMAKE_C_FLAGS="$C_FLAGS"
  -DCMAKE_C_FLAGS_RELEASE="$RELEASE_FLAGS"
  -DCMAKE_CXX_FLAGS="$CXX_FLAGS"
  -DCMAKE_CXX_FLAGS_RELEASE="$RELEASE_FLAGS"
  -DCMAKE_EXE_LINKER_FLAGS="$LINK_FLAGS"
  -DCMAKE_SHARED_LINKER_FLAGS="$LINK_FLAGS"
  -DCMAKE_MODULE_LINKER_FLAGS="$LINK_FLAGS"
  -DCMAKE_INSTALL_RPATH='$ORIGIN/../lib;$ORIGIN'
  -DCMAKE_INSTALL_RPATH_USE_LINK_PATH=OFF
  -DCMAKE_EXPORT_COMPILE_COMMANDS=ON
  -DBUILD_SHARED_LIBS=ON
)

log "Configuring Leptonica"
cmake -S "$LEPT_SRC" -B "$LEPT_BUILD" -G "$GENERATOR" \
  "${COMMON_CMAKE[@]}" \
  -DSW_BUILD=OFF \
  -DENABLE_ZLIB=ON \
  -DENABLE_PNG=ON \
  -DENABLE_JPEG=ON \
  -DENABLE_TIFF=ON \
  -DENABLE_GIF=OFF \
  -DENABLE_WEBP=OFF \
  -DENABLE_OPENJPEG=OFF \
  -DBUILD_PROG=OFF

log "Building Leptonica"
cmake --build "$LEPT_BUILD" --parallel
log "Installing Leptonica to $PREFIX"
cmake --install "$LEPT_BUILD"

# Only combine_tessdata and dawg2wordlist are built from the training
# tools. The rest need ICU and Pango (see docs/ORACLE.md). Disabling
# PkgConfig and ICU makes the training CMakeLists skip those tools
# instead of failing, and keeps the build the same on every machine.
log "Configuring Tesseract"
cmake -S "$TESS_SRC" -B "$TESS_BUILD" -G "$GENERATOR" \
  "${COMMON_CMAKE[@]}" \
  -DDISABLED_LEGACY_ENGINE=ON \
  -DFAST_FLOAT=ON \
  -DGRAPHICS_DISABLED=ON \
  -DOPENMP_BUILD=OFF \
  -DBUILD_TRAINING_TOOLS=ON \
  -DBUILD_TESTS=OFF \
  -DDISABLE_TIFF=OFF \
  -DDISABLE_ARCHIVE=ON \
  -DDISABLE_CURL=ON \
  -DINSTALL_CONFIGS=OFF \
  -DLeptonica_DIR="$PREFIX/lib/cmake/leptonica" \
  -DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON \
  -DCMAKE_DISABLE_FIND_PACKAGE_ICU=ON

log "Building Tesseract (tesseract, combine_tessdata, dawg2wordlist)"
cmake --build "$TESS_BUILD" --target tesseract combine_tessdata dawg2wordlist wordlist2dawg --parallel
log "Installing Tesseract to $PREFIX"
cmake --install "$TESS_BUILD"

for f in bin/tesseract bin/combine_tessdata bin/dawg2wordlist; do
  [ -x "$PREFIX/$f" ] || die "expected binary missing after install: $f"
done
[ -f "$PREFIX/lib/libleptonica.so" ] || die "libleptonica.so missing after install"
ls "$PREFIX"/lib/libtesseract.so* >/dev/null 2>&1 || die "libtesseract.so missing after install"

log "Packing $ARCHIVE"
rm -f "$ARCHIVE"
tar -czf "$ARCHIVE" -C "$PREFIX" bin lib include
log "Archive contents (first 50 entries):"
tar -tzf "$ARCHIVE" > "$WORK_DIR/archive-contents.txt"
head -50 "$WORK_DIR/archive-contents.txt"
SIZE="$(stat -c %s "$ARCHIVE" 2>/dev/null || stat -f %z "$ARCHIVE")"
SHA="$(sha256sum "$ARCHIVE" 2>/dev/null | cut -d ' ' -f 1 || shasum -a 256 "$ARCHIVE" | cut -d ' ' -f 1)"
log "Archive size: $SIZE bytes"
log "Archive sha256: $SHA"
log "Done. Binaries: $PREFIX/bin"
