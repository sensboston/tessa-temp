# Native oracle

The native oracle is Tesseract 5.5.5 with Leptonica 1.87.0, built from the
pinned upstream commits. Tests use it as the reference for the managed port
(see ARCHITECTURE.md section 9). It is never shipped with the library.

## What is built

| Item | Value |
|---|---|
| Leptonica | tag `1.87.0`, commit `13275a278eb55b5746e33f95fbf5a2c8f604b3ab` |
| Tesseract | tag `5.5.5`, commit `4292f6890aa86ef64eba32090358f40f69dd6d28` |
| Release tag | `oracle-5.5.5-r2` |
| Archive | `oracle-linux-x64.tar.gz` with `bin/`, `lib/`, `include/`, `share/` |

Binaries: `tesseract`, `tessdump`, `combine_tessdata`, `dawg2wordlist`, `wordlist2dawg`. `wordlist2dawg` is built because the upstream install rules include it whenever training tools are enabled.
Libraries: `libtesseract`, `libleptonica` (and `libcommon_training` for the
training tools). Headers: `include/tesseract/`, `include/leptonica/`. Data:
`share/tessdata/configs/` and `share/tessdata/tessconfigs/`, the 27 + 6
upstream config files, so the archive is self-contained for
`tessdump params <config>` and `-c` experiments.
Versions and commits are pinned in `oracle/versions.env`.

The build is patched with `oracle/patches/*.patch` before configure. The patch
adds the `TESS_DUMP_DIR` dump points and the code `tessdump` prints; see
`docs/DUMPS.md` for the formats and for what the patch changes.

## Build flags and why

Both projects are built with CMake, `Release`, shared libraries, into one
prefix. The important flags:

- `-O2 -ffp-contract=off` in `CMAKE_C_FLAGS` and `CMAKE_CXX_FLAGS`
  (also in the `*_RELEASE` variants, so `-O2` wins over the CMake default
  `-O3`). `-ffp-contract=off` stops the compiler from fusing multiply-add
  on its own, so the scalar dot product matches the managed reference
  exactly (ARCHITECTURE.md section 6). RyuJIT never contracts implicitly,
  so the managed side needs no setting.
- One patch in `oracle/build.sh`: upstream compiles
  `src/arch/dotproduct.cpp` with `-O3 -ffast-math`. `-ffast-math` implies
  `-ffp-contract=fast`, which would break the exact-generic oracle for
  that file. The script replaces it with `-O3 -ffp-contract=off` and
  fails if the expected line is not found.
- Tesseract: `-DDISABLED_LEGACY_ENGINE=ON` (we port exactly this build,
  ARCHITECTURE.md section 2), `-DFAST_FLOAT=ON` (`TFloat` is `float`),
  `-DGRAPHICS_DISABLED=ON` (no ScrollView), `-DOPENMP_BUILD=OFF`
  (single-threaded oracle), `-DBUILD_TESTS=OFF`.
- Training tools: `-DBUILD_TRAINING_TOOLS=ON`, but only `combine_tessdata`
  and `dawg2wordlist` are built. The other training tools need ICU and
  Pango (`text2image`), which would add dependencies to the archive
  binaries. The build passes `-DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON`
  and `-DCMAKE_DISABLE_FIND_PACKAGE_ICU=ON`, so the training CMakeLists
  skips those tools instead of failing, and the build is the same on
  every machine. `unicharset_extractor` is not needed.
- `-DDISABLE_TIFF=OFF` (TIFF image reading), `-DDISABLE_ARCHIVE=ON`,
  `-DDISABLE_CURL=ON` (no libarchive or libcurl dependency),
  `-DINSTALL_CONFIGS=OFF` (the archive stays `bin/`, `lib/`, `include/`).
- Leptonica: `-DENABLE_ZLIB=ON -DENABLE_PNG=ON -DENABLE_JPEG=ON
  -DENABLE_TIFF=ON` (image reading), `-DENABLE_GIF=OFF
  -DENABLE_WEBP=OFF -DENABLE_OPENJPEG=OFF -DBUILD_PROG=OFF` (no extra).
- `-DINSTALL_CONFIGS=ON`: the upstream `tessdata/configs` and
  `tessdata/tessconfigs` are installed into `share/tessdata/` and packed, so
  the archive carries the config files `tessdump params` and the `-c` option
  of the CLI can use.
- The dump patch (`oracle/patches/0001-tess-dump.patch`) is applied to the
  Tesseract source right after the clone, then the `-ffast-math` edit below.
  The build fails if the patch does not apply, so a silent loss of the dump
  points is not possible. A second Tesseract build directory with
  `-DBUILD_SHARED_LIBS=OFF` produces `libtesseract.a` only to link
  `bin/tessdump`; `lib/libtesseract.so` and `bin/tesseract` come from the
  first, shared build and are unchanged.
- `-DBUILD_SHARED_LIBS=ON` and install RPATH `$ORIGIN/../lib:$ORIGIN`.
  After unpacking, the binaries find `libtesseract` and `libleptonica`
  in the archive `lib/` directory. No install and no `LD_LIBRARY_PATH`
  are needed. `CMAKE_INSTALL_RPATH_USE_LINK_PATH=OFF` keeps absolute
  build paths out of the installed binaries.
- `ENABLE_NATIVE` stays off, so the binaries are not tied to the build
  CPU.

Coverage build (for M0.12, not published now): `COVERAGE=1` uses
`--coverage -O0` (plus `-ffp-contract=off`) and `--coverage` link flags. It
adds `--coverage` to the static library and to `tessdump` as well, so the
coverage of the dump code is counted like the rest.

## How to rebuild

Prerequisites: git, cmake, a C/C++ compiler, ninja or make, and the image
dev headers listed in the apt section below.

```sh
bash oracle/build.sh
```

This clones both upstream repositories at the pinned tags, verifies the
commits, builds and installs into `./oracle-build/prefix`, and packs
`./oracle-linux-x64.tar.gz`. Each run starts from a clean work directory.
Environment variables: `COVERAGE=1`, `ORACLE_WORK_DIR`,
`ORACLE_ARCHIVE`, `CMAKE_GENERATOR`.

## How to download

```sh
ORACLE_DIR=$(tools/oracle/fetch.sh)
```

The script downloads the archive from the release named in
`oracle/versions.env` with `gh release download`, unpacks it into
`artifacts/oracle`, and prints that path. It works locally and in CI.
You need `gh` authenticated (`gh auth login`) and a git checkout of this
repository (or set `GH_REPO`). If the release does not exist yet, the
script falls back to `ORACLE_RELEASE_FALLBACK` of the same file (currently
`oracle-5.5.5-r1`) and says so, so `build.yml` keeps running between the merge
of a new oracle version and its publication; if that release is missing too,
it stops with a clear error. Set `ORACLE_DEST` to unpack elsewhere.

## How to run

After unpacking, run the binaries directly. The RPATH described above
makes them work without any setup:

```sh
artifacts/oracle/bin/tesseract --version
artifacts/oracle/bin/tesseract image.png stdout --tessdata-dir /path/to/tessdata
artifacts/oracle/bin/combine_tessdata
artifacts/oracle/bin/dawg2wordlist
artifacts/oracle/bin/tessdump tessdata artifacts/corpus/models/tessdata_fast eng
```

`combine_tessdata` without arguments prints its usage. `dawg2wordlist`
takes `<unicharset> <dawgfile> <wordlistfile>`. `tessdump` prints the dumps
the managed tests compare against; `docs/DUMPS.md` has the commands.

To write the dumps while the engine runs, set `TESS_DUMP_DIR`:

```sh
TESS_DUMP_DIR=/tmp/dumps artifacts/oracle/bin/tesseract image.png stdout \
  --tessdata-dir /path/to/tessdata -l eng --oem 1 --psm 6
```

## apt packages

Only the oracle workflow installs packages with apt. The normal CI
(`build.yml`) must stay apt-free (MILESTONES.md, M0.1), and the oracle
workflow runs rarely, so the apt cost is fine there.

Checked against the `ubuntu-24.04` runner image
(actions/runner-images, `Ubuntu2404-Readme.md`):

| Package | On the image | Installed with apt | Why |
|---|---|---|---|
| cmake 3.31.6 | yes | no | already present |
| ninja 1.13.2 | yes | no | already present |
| pkg-config | yes | no | already present, and not needed (see training tools above) |
| libicu-dev | yes | no | already present, and not needed (see training tools above) |
| gcc / g++ 13 | yes | no | already present |
| libpng-dev | no | yes | Leptonica PNG support |
| libjpeg-dev | no | yes | Leptonica JPEG support |
| libtiff-dev | no | yes | Leptonica and Tesseract TIFF support |
| zlib1g-dev | no | yes | Leptonica zlib support |

The workflow installs exactly the last four packages.

## CI checks

`.github/workflows/oracle.yml` runs on `ubuntu-24.04` with a 60 minute
timeout. On pull requests that touch `oracle/**` or the workflow itself
it builds, checks, and uploads the archive as an artifact. On
`workflow_dispatch` from `main` it also publishes the archive as an asset
of the release named in `oracle/versions.env` (only that job has
`contents: write`).

Checks after the build, run against the unpacked archive:

- `tesseract --version` contains `5.5.5` and `leptonica-1.87.0`.
- `tesseract --list-langs` with an empty tessdata directory does not crash.
- `ldd` on the three binaries shows no `not found`, and `libleptonica`
  resolves inside the archive, not to `/usr/lib`.
- `combine_tessdata` without arguments prints its usage.
- `tessdump tessdata`, `unicharset` and `recoder` run on all 12 models; the
  output has the format line, the `lstm` component, the unicharset size and
  the recoder code range; a second run gives identical bytes; `tessdump model`
  writes the same three files as the three commands.
- `tessdump params` is byte identical to `tesseract --print-parameters`, with
  no config and with each of the 27 upstream configs, and at least 5 of those
  configs change a value.
- `tessdump binarize` of `pages/phototest.tif` is byte identical to the
  `*.binarized.pnm` the `TESS_DUMP_DIR` dump point writes in a normal OCR run,
  and a second run writes the same bytes. The dumps are uploaded as the
  `oracle-dumps` artifact.
- Every compile command in `compile_commands.json` contains
  `-ffp-contract=off` and none contains `-ffast-math` (also checked in
  `CMakeCache.txt`). The proof is written to the CI log and, on pull
  requests, to a PR comment.

Each step writes its log to `ci-logs/`. On failure, the workflow posts
the log tails as a PR comment. On success, it posts the version output,
the flag proof, the dump checks with the first lines of the three `eng`
dumps, and the archive size and hash as a PR comment.

The dump checks require the corpus, so the workflow paths include
`corpus/**` and `tools/oracle/**` as well as `oracle/**`.
