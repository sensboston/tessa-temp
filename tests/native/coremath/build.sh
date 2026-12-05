#!/usr/bin/env bash
# Build the CORE-MATH reference harness and write coremath-expected.txt.
# Usage: tests/native/coremath/build.sh OUTPUT_FILE [WORKDIR]
# The CORE-MATH files in core-math/ are verbatim copies from commit
# e2e6db2d8dcbef1d586b0c7f10935822d0958d3e of https://gitlab.inria.fr/core-math/core-math
# (src/binary64/sin/sin.c, cos/cos.c, atan2/atan2.c, atan2/tint.h, tan/tan.c and LICENSE).
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="${1:?output file}"
work="${2:-${RUNNER_TEMP:-/tmp}}"
(cd "$here/core-math" && sha256sum -c ../core-math.sha256)
mkdir -p "$work"
# -ffp-contract=off: the generator and the harness arithmetic must not be fused.
# The libm calls go through volatile function pointers, so the compiler cannot fold them.
gcc -O2 -std=gnu11 -ffp-contract=off -Wno-unknown-pragmas ${COREMATH_CFLAGS:-} \
    -I "$here/core-math" "$here/harness.c" \
    "$here/core-math/sin.c" "$here/core-math/cos.c" "$here/core-math/atan2.c" "$here/core-math/tan.c" \
    -lm -o "$work/coremath-harness"
"$work/coremath-harness" "$out"
