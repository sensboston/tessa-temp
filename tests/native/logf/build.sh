#!/usr/bin/env bash
# No native approximation generates the reference: both functions are real glibc logf.
set -euo pipefail
: "${RUNNER_TEMP:?}"
exe="$RUNNER_TEMP/logf-harness"
g++ -DNDEBUG -O2 -ffp-contract=off -fno-builtin-logf -std=c++17 \
    tests/native/logf/harness.cpp -ldl -lm -o "$exe"
fma="$(GLIBC_TUNABLES=glibc.cpu.hwcaps=FMA,AVX2 "$exe" --identify)"
sse2="$(GLIBC_TUNABLES=glibc.cpu.hwcaps=-FMA,-AVX2 "$exe" --identify)"
# Prove that the guard rejects a loader explicitly selecting SSE2. A hardware
# feature check by itself would not catch GLIBC_TUNABLES disabling FMA.
if GLIBC_TUNABLES=glibc.cpu.hwcaps=-FMA,-AVX2 "$exe" --probe "$fma" "$sse2" unused; then
    echo 'FAIL: logf reference guard accepted the SSE2 loader selection.' >&2
    exit 1
fi
# Do not override GLIBC_TUNABLES here: the real default loader choice must be FMA.
"$exe" --scan "$fma" "$sse2" "$RUNNER_TEMP/logf-expected.txt"
test -s "$RUNNER_TEMP/logf-expected.txt"
wc -l "$RUNNER_TEMP/logf-expected.txt"
