#!/usr/bin/env bash
# Build the native Tesseract oracle and pack it into oracle-linux-x64.tar.gz.
# See docs/ORACLE.md for what is built and why.
#
# The build has three parts:
#   1. Leptonica and Tesseract, patched with oracle/patches/*.patch, shared
#      libraries for bin/ and lib/ of the archive;
#   2. a second Tesseract build with a static libtesseract.a, only to link
#      bin/tessdump (see oracle/tools/CMakeLists.txt);
#   3. the archive: bin, lib, include and share (the upstream configs).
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

# Absolute paths: the tools project takes TESSERACT_SOURCE_DIR, and CMake
# resolves a relative include directory against the project source directory,
# which would silently produce oracle/tools/./oracle-build/... instead.
abspath() {
  local path="$1"
  case "$path" in
    /*) printf '%s\n' "$path" ;;
    *) mkdir -p "$(dirname "$path")"; printf '%s/%s\n' "$(cd "$(dirname "$path")" && pwd)" "$(basename "$path")" ;;
  esac
}
WORK_DIR="$(abspath "${ORACLE_WORK_DIR:-./oracle-build}")"
ARCHIVE="$(abspath "${ORACLE_ARCHIVE:-./oracle-linux-x64.tar.gz}")"
PREFIX="$WORK_DIR/prefix"
LEPT_SRC="$WORK_DIR/leptonica-src"
LEPT_BUILD="$WORK_DIR/leptonica-build"
TESS_SRC="$WORK_DIR/tesseract-src"
TESS_BUILD="$WORK_DIR/tesseract-build"
# Static libtesseract.a for tessdump only; see docs/ORACLE.md.
TESS_STATIC_BUILD="$WORK_DIR/tesseract-static-build"
TOOLS_SRC="$SCRIPT_DIR/tools"
TOOLS_BUILD="$WORK_DIR/tools-build"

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

# Apply the dump patch (and any later one, in name order). See docs/DUMPS.md
# for what the patch adds and docs/ORACLE.md for why it is a patch and not a
# copy of the upstream files.
log "Applying patches from oracle/patches"
shopt -s nullglob
PATCHES=("$SCRIPT_DIR"/patches/*.patch)
shopt -u nullglob
[ "${#PATCHES[@]}" -gt 0 ] || die "no patches found in oracle/patches"
for patch in "${PATCHES[@]}"; do
  log "Applying $(basename "$patch")"
  git -C "$TESS_SRC" apply --verbose "$patch" || die "failed to apply $(basename "$patch")"
done
grep -q "TESS_DUMP_DIR" "$TESS_SRC/src/ccutil/tessdump.cpp" ||
  die "the dump patch did not add src/ccutil/tessdump.cpp; review oracle/patches"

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
# The oracle keeps upstream's optimized dot product, but coverage needs -O0
# even there. Keep the floating-point flag and all other oracle settings.
if [ "$COVERAGE" = "1" ]; then
  sed -i 's/-O3 -ffp-contract=off/-O0 -ffp-contract=off/' "$TESS_SRC/CMakeLists.txt"
fi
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
)

log "Configuring Leptonica"
cmake -S "$LEPT_SRC" -B "$LEPT_BUILD" -G "$GENERATOR" \
  "${COMMON_CMAKE[@]}" \
  -DBUILD_SHARED_LIBS=ON \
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
  -DBUILD_SHARED_LIBS=ON \
  -DDISABLED_LEGACY_ENGINE=ON \
  -DFAST_FLOAT=ON \
  -DGRAPHICS_DISABLED=ON \
  -DOPENMP_BUILD=OFF \
  -DBUILD_TRAINING_TOOLS=ON \
  -DBUILD_TESTS=OFF \
  -DDISABLE_TIFF=OFF \
  -DDISABLE_ARCHIVE=ON \
  -DDISABLE_CURL=ON \
  -DINSTALL_CONFIGS=ON \
  -DLeptonica_DIR="$PREFIX/lib/cmake/leptonica" \
  -DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON \
  -DCMAKE_DISABLE_FIND_PACKAGE_ICU=ON

# The dump points live in libtesseract, so the library must be built too.
log "Building Tesseract (libtesseract, tesseract, combine_tessdata, dawg2wordlist)"
cmake --build "$TESS_BUILD" --target libtesseract tesseract combine_tessdata dawg2wordlist \
  wordlist2dawg --parallel
log "Installing Tesseract to $PREFIX"
cmake --install "$TESS_BUILD"

# Static libtesseract.a in its own build directory, only for bin/tessdump.
# The shared library above stays exactly as it is: hidden visibility, same
# flags. tessdump links the static archive whole, so the global *_VAR
# constructors that register the parameters run and every internal symbol
# (TessdataManager, LSTMRecognizer, UNICHARSET, UnicharCompress) is present.
log "Configuring static Tesseract for tessdump"
cmake -S "$TESS_SRC" -B "$TESS_STATIC_BUILD" -G "$GENERATOR" \
  "${COMMON_CMAKE[@]}" \
  -DBUILD_SHARED_LIBS=OFF \
  -DDISABLED_LEGACY_ENGINE=ON \
  -DFAST_FLOAT=ON \
  -DGRAPHICS_DISABLED=ON \
  -DOPENMP_BUILD=OFF \
  -DBUILD_TRAINING_TOOLS=OFF \
  -DBUILD_TESTS=OFF \
  -DDISABLE_TIFF=OFF \
  -DDISABLE_ARCHIVE=ON \
  -DDISABLE_CURL=ON \
  -DINSTALL_CONFIGS=OFF \
  -DLeptonica_DIR="$PREFIX/lib/cmake/leptonica" \
  -DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON \
  -DCMAKE_DISABLE_FIND_PACKAGE_ICU=ON
log "Building static libtesseract.a"
cmake --build "$TESS_STATIC_BUILD" --target libtesseract --parallel
[ -f "$TESS_STATIC_BUILD/libtesseract.a" ] ||
  die "expected libtesseract.a in $TESS_STATIC_BUILD"

log "Building tessdump from oracle/tools"
cmake -S "$TOOLS_SRC" -B "$TOOLS_BUILD" -G "$GENERATOR" \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX="$PREFIX" \
  -DCMAKE_CXX_FLAGS="$CXX_FLAGS" \
  -DCMAKE_CXX_FLAGS_RELEASE="$RELEASE_FLAGS" \
  -DCMAKE_EXE_LINKER_FLAGS="$LINK_FLAGS" \
  -DTESSERACT_SOURCE_DIR="$TESS_SRC" \
  -DTESSERACT_STATIC_LIB="$TESS_STATIC_BUILD/libtesseract.a" \
  -DTESSERACT_BUILD_DIR="$TESS_STATIC_BUILD" \
  -DLEPTONICA_INCLUDE_DIR="$PREFIX/include/leptonica" \
  -DLEPTONICA_LIBRARY="$PREFIX/lib/libleptonica.so"
cmake --build "$TOOLS_BUILD" --parallel
cmake --install "$TOOLS_BUILD"

for f in bin/tesseract bin/tessdump bin/combine_tessdata bin/dawg2wordlist; do
  [ -x "$PREFIX/$f" ] || die "expected binary missing after install: $f"
done
[ -f "$PREFIX/lib/libleptonica.so" ] || die "libleptonica.so missing after install"
ls "$PREFIX"/lib/libtesseract.so* >/dev/null 2>&1 || die "libtesseract.so missing after install"

log "Packing $ARCHIVE"
rm -f "$ARCHIVE"
# share/ carries the upstream tessdata configs (INSTALL_CONFIGS=ON), so the
# archive is self-contained for tessdump params and for -c experiments.
for f in share/tessdata/configs/tsv share/tessdata/configs/hocr; do
  [ -f "$PREFIX/$f" ] || die "expected upstream config missing after install: $f"
done

tar -czf "$ARCHIVE" -C "$PREFIX" bin lib include share
log "Archive contents (first 50 entries):"
tar -tzf "$ARCHIVE" > "$WORK_DIR/archive-contents.txt"
head -50 "$WORK_DIR/archive-contents.txt"
SIZE="$(stat -c %s "$ARCHIVE" 2>/dev/null || stat -f %z "$ARCHIVE")"
SHA="$(sha256sum "$ARCHIVE" 2>/dev/null | cut -d ' ' -f 1 || shasum -a 256 "$ARCHIVE" | cut -d ' ' -f 1)"
log "Archive size: $SIZE bytes"
log "Archive sha256: $SHA"
log "Done. Binaries: $PREFIX/bin"
