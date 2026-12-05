#!/usr/bin/env bash
# Throwaway research build (not product code). Usage: run_expf.sh WORKDIR
# WORKDIR contains arm/math (Arm optimized-routines) and expf_cmp.c. Run the result with the
# glibc 2.39 loader: ld-linux-x86-64.so.2 --library-path <dir with 2.39 libc and libm> ./expf_cmp
set -euo pipefail
cd "${1:?}"
A=arm/math
cat > shim/armexp.h <<'EOF'
#include <math.h>
#include <stdint.h>
#define expf ARM_EXPF_NAME
EOF
for v in fma nofma; do
  FL="-O2 -std=gnu11 -w"
  [ $v = fma ] && FL="$FL -mfma -mavx2"
  gcc $FL -DWANT_ERRNO=0 -DUSE_GLIBC_ABI=0 -DARM_EXPF_NAME=arm_expf_$v -include shim/armexp.h -I $A -I $A/include \
    -c $A/scalar/ha/expf.c -o armexpf_$v.o
done
gcc -O2 -std=gnu11 -w -DWANT_ERRNO=0 -DUSE_GLIBC_ABI=0 -I $A -I $A/include -c $A/scalar/ha/exp2f_data.c -o armexpf_data.o
gcc -O2 -std=gnu11 -w -DWANT_ERRNO=0 -DUSE_GLIBC_ABI=0 -I $A -I $A/include -c $A/scalar/math_errf.c -o armexpf_err.o
gcc -O2 -fopenmp -std=gnu11 -c expf_cmp.c -o expf_cmp.o
gcc -fopenmp expf_cmp.o armexpf_*.o -o expf_cmp -lm
