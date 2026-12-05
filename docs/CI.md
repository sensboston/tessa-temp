# CI

`.github/workflows/build.yml` has two jobs.

**reference** (ubuntu-24.04) fetches the native oracle and the corpus, then runs
`tools/reference/run-all.sh`, which runs every `tools/reference/[0-9]*.sh` in name order. Each
script builds or runs a native harness against upstream Tesseract 5.5.5 or the oracle, logs to
`ci-logs/<name>.log`, and calls `publish NAME PATH` (from `tools/reference/lib.sh`) to put its
reference file or directory into `$REF_OUT/NAME/`. Everything in `$REF_OUT` is uploaded as one
artifact, `references`. Intermediate files may stay in `$RUNNER_TEMP` for later scripts (for
example the upstream clone made by `040-list-reference.sh`).

**test** runs on ubuntu, windows and macos for net8.0 and net10.0. It downloads `references` to
`refs/`, fetches the corpus, and `tools/reference/export-refs.sh` exports for every
`refs/<base>-reference`:

- `TESS_<BASE>_REFERENCE` = the directory;
- `TESS_<BASE>_EXPECTED` = `refs/<base>-reference/<base>-expected.txt`;
- `TESS_CORPUS_DIR`.

(`<BASE>` is upper case with dashes as underscores.) All tests run on all six legs; there is no
per-OS test filter, so every bit-exact comparison is also checked on Windows and macOS.

## Adding a reference in a task

1. Add `tools/reference/NNN-name.sh` (next free number, step 10). Start it with
   `set -euo pipefail` and `source tools/reference/lib.sh`, log to `ci-logs/name-reference.log`,
   and end with `publish name-reference "<path>"`.
2. Name the main file `name-expected.txt` if the test reads one file.
3. Read `TESS_NAME_REFERENCE` or `TESS_NAME_EXPECTED` in the test; fail if it is missing and the
   environment variable `CI` is `true`, return quietly otherwise.
4. Do not edit `build.yml`. Parallel pull requests then do not conflict.

Linking a harness with the oracle's Leptonica: `-lleptonica` from `$TESS_ORACLE_DIR/lib`.

## Running tests locally against CI references

Download the `references` artifact of a CI run into `refs/`, then run
`bash tools/reference/export-refs.sh` with `GITHUB_ENV` pointing to a file and source it, or set
the variables by hand.
