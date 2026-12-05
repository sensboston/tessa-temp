#!/usr/bin/env bash
# Throwaway research build (not product code). Usage: build.sh WORKDIR
# WORKDIR must contain: fbp/ (FreeBSD msun sources; math_private.h with the long double
# __CONCAT(0x1.8p, LDBL_MANT_DIG) replaced by 0x1.8p63L), cm/ (CORE-MATH checkout),
# arm/ (Arm optimized-routines checkout, math/ directory) and compare.c.
set -euo pipefail
W=${1:?}
cd "$W"
mkdir -p shim/machine
cat > shim/machine/endian.h <<'EOF'
#include <endian.h>
#define _BYTE_ORDER __BYTE_ORDER
#define _LITTLE_ENDIAN __LITTLE_ENDIAN
#define _BIG_ENDIAN __BIG_ENDIAN
EOF
cat > shim/fbshim.h <<'EOF'
#include <math.h>
#include <sys/types.h>
#include <stdint.h>
#include <float.h>
typedef double __double_t; typedef float __float_t;
#define __weak_reference(a,b)
#define __strong_reference(a,b)
#define __always_inline inline __attribute__((always_inline))
#define __predict_false(x) (x)
#define __predict_true(x) (x)
#define __FBSDID(x)
#define __RCSID(x)
#define __sym_compat(a,b,c)
#define __weak_symbol
#define __hidden
#define __pure2
#define sin fb_sin
#define cos fb_cos
#define atan2 fb_atan2
#define atan fb_atan
double fb_atan(double);
#define __ieee754_rem_pio2 fb_rem_pio2
#define __kernel_rem_pio2 fb_krem
#define __kernel_sin fb_ksin
#define __kernel_cos fb_kcos
EOF
cat > shim/armshim.h <<'EOF'
#include <math.h>
#include <stdint.h>
#define atan2 arm_atan2
#define atan arm_atan
EOF
CF="-O2 -ffp-contract=off -fno-builtin -w"
for f in s_sin s_cos e_atan2 s_atan k_sin k_cos k_rem_pio2; do
  gcc $CF -include shim/fbshim.h -I shim -I fbp -c fbp/$f.c -o fb_$f.o
done
# CORE-MATH exports cr_sin, cr_cos, cr_atan2.
for f in sin cos atan2; do
  gcc $CF -std=gnu11 -c cm/src/binary64/$f/$f.c -o cm_$f.o
done
# Arm pa atan2 (MIT OR Apache-2.0 WITH LLVM-exception).
A=arm/math
gcc $CF -DWANT_ERRNO=0 -DWANT_EXPERIMENTAL_MATH=1 -include shim/armshim.h -I $A -I $A/include -I $A/scalar/pa \
  -c $A/scalar/pa/atan2.c -o arm_atan2.o
for f in pa/atan_data math_err; do gcc $CF -DWANT_ERRNO=0 -DWANT_EXPERIMENTAL_MATH=1 -include shim/armshim.h -I $A -I $A/include -I $A/scalar/pa -c $A/scalar/$f.c -o arm_$(basename $f).o; done
gcc -O2 -fopenmp -std=gnu11 -c compare.c -o compare.o
gcc -fopenmp compare.o fb_*.o cm_*.o arm_*.o -o compare -lm
