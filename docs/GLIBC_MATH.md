# libm calls in the LSTM build

Upstream 5.5.5, `DISABLED_LEGACY_ENGINE=ON`. Searched `src/api`, `ccmain`, `ccstruct`, `ccutil`,
`dict`, `lstm`, `textord`, `wordrec`, `arch`. Legacy files are those of `TESSERACT_SRC_LEGACY` in
`cmake/SourceLists.cmake`. "Ported" means a C# file for the code exists on main today.
Exact operations (`sqrt`, `fabs`, `floor`, `ceil`, `fmod`) are not listed; `%` on `double` in C#
is `fmod` and is exact.

## Decision (project owner, 2026-12-05)

1. **`Expf`** is attributed to Arm optimized-routines `math/scalar/ha/expf.c` and
   `exp2f_data.c`, commit `414526d7a12976a70f882082ed25d8c8752fea35` (MIT), like `Logf`. The
   research below showed it identical to glibc 2.39 `e_expf.c` (0 differences over all 2^32
   floats with FMA). The C# was checked against the Arm source line by line (code, thresholds,
   the 32-entry table and the three scaled coefficients: all equal); only the header changed.
   License text: `docs/licenses/Arm-expf-MIT.txt`, packed like the logf license.
2. **Double `sin`, `cos`, `tan`, `atan2`** are ports of CORE-MATH (MIT, correctly rounded), not of
   glibc (LGPL, not correctly rounded). `CCUtil/CoreMath*.cs`; no `Math.Sin`, `Math.Cos`,
   `Math.Atan2`, `Math.Exp` or `Math.Log` anywhere. License text: `docs/licenses/CORE-MATH-MIT.txt`.
   `GlibcMath.Double.cs` is gone; `Sqrt` and `Sqrtf` (IEEE exact) are in `CCUtil/IeeeMath.cs`.
3. The result is checked bit for bit against the real CORE-MATH C sources in the CI reference
   job (`tools/reference/280-coremath-reference.sh`, `tests/native/coremath`), on more than 18
   million inputs; see "Verification" below.
4. `LLSQ::vector_fit` results (two floats) are serialized again by the fitting oracle
   (`tests/native/fitting/harness.cpp`) and compared bit for bit with the native glibc build.

## Double precision

| Function | Upstream call | In LSTM build | Ported |
|---|---|---|---|
| atan2 | `ccstruct/linlsq.cpp:254` (`LLSQ::vector_fit`) | yes | yes (`CCStruct/LLSQ.cs`, `CoreMath.Atan2`) |
| cos, sin | `ccstruct/linlsq.cpp:255` | yes | yes (`CoreMath.Cos`, `CoreMath.Sin`) |
| cos, sin | `ccstruct/points.cpp:129-130` (`FCOORD::from_direction`, 256 distinct inputs) | yes | no (`angle_from_direction` is ported) |
| atan2, cos, sin | `api/pdfrenderer.cpp:278-282` (`AffineMatrix`) | yes (PDF renderer) | no |
| tan | `textord/baselinedetect.cpp:82,566,578,611` | yes | yes (`CoreMath.Tan`) |
| cos, sin | `textord/baselinedetect.cpp:491,653` | yes | yes (`CoreMath.Cos`, `CoreMath.Sin`) |
| pow | `ccutil/scanutils.cpp:180` (`pow(10.0, exponent)`, float parsing) | yes | no (`ScanUtils.cs` has no `pow` yet) |
| exp | `ccmain/applybox.cpp:264` (`exp(1.0)`, a constant GCC folds) | yes | no |
| log | `ccutil/qrsequence.h:35` (`log(N) / log(2.0)`) | header used only by `osdetect.cpp` | no |
| asin, pow, log | `wordrec/chop.cpp:122`, `wordrec/associate.cpp:128`, `wordrec/language_model.cpp:46-47,1428` | no, legacy | no |
| log | `ccmain/osdetect.cpp:423` (argument is `float`, so `logf`) | no, legacy | no |

## Single precision

| Function | Upstream call | In LSTM build | Ported |
|---|---|---|---|
| expf | `lstm/functions.h:231`, `lstm/networkio.cpp:32` | yes | yes (`GlibcMath.Expf`, Arm optimized-routines algorithm) |
| logf | `lstm/networkio.cpp:583` | yes | yes (`Logf`) |
| atan2f | `ccstruct/points.h:101,238` | yes | yes (`Atan2f`) |
| expf | `wordrec/language_model.h:113` | no, legacy | no |
| log2f | `wordrec/language_model.cpp:987` | no, legacy | no |
| powf, logf | `lstm/weightmatrix.cpp:33,581-582,639` (Adam and weight histogram, training) | no, training | no |

So today `atan2`, `sin` and `cos` of `LLSQ::vector_fit` and `tan`, `sin` and `cos` of `baselinedetect`
are reached by ported code (now `CoreMath`), and no float function is missing for ported code. `pow`
(scanutils), `sin`/`cos` (`FCOORD::from_direction`) and `atan2`/`sin`/`cos` (PDF renderer) are
needed by code that is not ported yet.

## Licenses of the glibc 2.39 sources

Checked in the `glibc-2.39` tag.

| glibc file | License in the file header |
|---|---|
| `sysdeps/ieee754/dbl-64/e_atan2.c`, `s_sin.c`, `s_cos.c`, `s_tan.c`, `s_atan.c`, `e_asin.c` | IBM Accurate Mathematical Library, Copyright FSF 2001-2024, GNU LGPL 2.1 or later |
| `atnat.h`, `atnat2.h`, `dla.h`, `mydefs.h`, `usncs.h`, `uasncs.h`, `utan.h`, `branred.c`, `branred.h`, `sincostab.c`, `uatan.tbl` (helpers and tables of the same functions) | same, LGPL 2.1 or later |
| `s_sincos.c` | LGPL 2.1 or later |
| `e_exp.c`, `e_log.c`, `e_pow.c`, `e_log2.c`, `e_exp_data.c`, `e_log_data.c`, `math_config.h` | LGPL 2.1 or later in glibc (the algorithms come from Arm optimized-routines, MIT OR Apache-2.0 WITH LLVM-exception upstream) |
| `sysdeps/ieee754/flt-32/e_atan2f.c`, `s_atanf.c` (already ported) | Sun permissive notice |

None of the IBM files carries a Sun or IBM permissive notice: the FSF header replaced it. A
line-by-line port of `atan2`, `sin` and `cos` would be a derivative of LGPL-2.1+ code, which
does not fit an Apache-2.0 package without a decision. No double function has been ported.


## Implementation

Source: https://gitlab.inria.fr/core-math/core-math, commit
`e2e6db2d8dcbef1d586b0c7f10935822d0958d3e` (2026-12-04, the head of the repository when the
ports were made). The C files used verbatim by the reference harness are in
`tests/native/coremath/core-math/` with their SHA-256 sums; `LICENSE` of the repository is the MIT
text in `docs/licenses/CORE-MATH-MIT.txt`.

| C# file | CORE-MATH source | Copyright in the source |
|---|---|---|
| `CoreMath.cs` (`Sin`, shared reduction, `u128_tod`, polynomial evaluation) | `src/binary64/sin/sin.c` | 2026 Paul Zimmermann and Alexei Sibidanov |
| `CoreMath.Cos.cs` (`Cos`) | `src/binary64/cos/cos.c` | 2026 Paul Zimmermann |
| `CoreMath.Atan2.cs` (`Atan2`) | `src/binary64/atan2/atan2.c` | 2024-2025 Paul Zimmermann and Alexei Sibidanov |
| `CoreMath.Tan.cs` (`Tan`, `dint64_t` arithmetic, argument reduction) | `src/binary64/tan/tan.c` | 2022-2025 Paul Zimmermann and Tom Hubrecht |
| `CoreMath.TanTables.cs` | tables of `tan.c` (`Tinv`, `T`, `S`, `C`, `PS`, `PC`, `SC`) | as above |
| `CoreMath.Tint.cs` (192-bit arithmetic) | `src/binary64/atan2/tint.h` | 2023-2024 Paul Zimmermann and Alexei Sibidanov |
| `CoreMath.Tables.cs` | tables of `sin.c` (shared by `cos.c`, checked identical) and `atan2.c` | as above |
| `CoreMath.Atan2Exact.cs` | not CORE-MATH: see below | this project |

The structure and names follow the C code, with a comment naming the C function in front of
each C# function. Only exact operations are used: `double` arithmetic (RyuJIT never contracts to
FMA), `Math.FusedMultiplyAdd` where the C code writes `__builtin_fma`, `Math.Round` (nearest
even, for `roundeven`), `Math.Abs`, `Math.CopySign`, `Math.Max`, `Math.Min`, bit conversions,
`Math.BigMul` and `UInt128` for the 128-bit integers. The tables were converted by a script from
the C text (hexadecimal floats to round-trip decimal, `U128(low, high)` to `new UInt128(high, low)`).
Floating-point status flags and `errno` are not modeled. The result of a correctly rounded function
does not depend on whether the C code is compiled with FMA contraction, so the C# agrees with
every build of the C code.

**Hard case outside CORE-MATH.** The accurate path of `atan2` keeps about 129 bits beyond the
rounding position. For `y = 0x1.8000000000003p-51`, `x = 0x1.0000000000003p+0` (named in a
comment of `atan2.c`) the result lies within 2^-152 ulp of a rounding boundary, and the C code
prints "Unexpected worst-case found, please report to core-math@inria.fr" and calls `exit(1)`
(reproduced with the sources above at `-O0` and `-O2`). The C# `tint_tod` calls
`Atan2Exact` in that situation instead: Euler's series for `atan` in 400-bit integer arithmetic
(`BigInteger`), exact quadrant handling and round to nearest even. It returns
`0x1.7ffffffffffffp-51` for the case above (the exact value, computed independently with
rational arithmetic, is 1.2e-46 ulp above the midpoint). The test `Atan2ExactAgreesWithCoreMath`
checks that it equals `CoreMath.Atan2` on 20 000+ inputs of the sets below (it takes about 0.2 ms per call and is used only in this situation). The reference harness leaves the case
out of its input list because the C code cannot answer it.

## Verification

**Against the real CORE-MATH C code (bit for bit).** `tests/native/coremath/harness.c`, built by
`tests/native/coremath/build.sh` in the reference job (gcc 13, `-O2 -ffp-contract=off`, the files of
`tests/native/coremath/core-math` after a SHA-256 check), writes one FNV-1a hash per block of 256
inputs. `CoreMathTests` (`TESS_COREMATH_EXPECTED`) regenerates the same inputs (splitmix64 from a
fixed seed, mirrored in C and C#) and compares every block, on all six CI legs, so the result
is identical on Linux, Windows and macOS. A NaN result is hashed as one canonical NaN (its payload
from hardware arithmetic is CPU dependent); the NaN rules that are defined by bit operations are
unit tests. On a mismatch the test names the set, the block and the first inputs;
`harness --dump FUNC SET BLOCK` prints the reference values of a block.

| Function | Set | Inputs |
|---|---|---:|
| sin, cos | `bits`: random 64-bit patterns (all finite, inf, NaN) | 2 000 000 |
| | `wide4pi`: uniform in [-4pi, 4pi] | 2 000 000 |
| | `halfpi`: uniform in [-pi/2, pi/2] (range of `theta = 0.5 * atan2` in `vector_fit`) | 1 000 000 |
| | `expsweep`: random sign and mantissa, exponent -40 to 45 (tiny, small, moderate path, 2^31 threshold) | 1 000 000 |
| | `special`: about 70 base values with their neighbours up to 2 ulp away, both signs, plus inf and NaNs (726 in all) | 726 |
| tan | `bits`: random 64-bit patterns (all finite, inf, NaN) | 2 000 000 |
| | `wide4pi`: uniform in [-4pi, 4pi] | 1 000 000 |
| | `halfpi`: uniform in [-pi/2, pi/2] | 1 000 000 |
| | `small`: uniform in [-0.2, 0.2] (the range of skew angles of `baselinedetect`) | 1 000 000 |
| | `expsweep`: random sign and mantissa, exponent -40 to 45 | 1 000 000 |
| | `special`: the 726 special values (neighbours of pi/2 multiples, 0x1.d12ed0af1a27fp-27, 2^-27, 2^31, 2^52, ..., inf, NaNs) | 726 |
| atan2 | `bits`: random pairs of 64-bit patterns | 2 000 000 |
| | `coord`: integer coordinates in [-4096, 4095] | 1 000 000 |
| | `variance`: random sign and mantissa, exponent -10 to 33 (about 1e-3 to 1e10) | 1 000 000 |
| | `llsq`: `(2 * covariance, x_variance - y_variance)` of 2 to 40 random integer points of a 4000 x 4000 page, computed with `LLSQ` | 1 000 000 |
| | `ratio`: y/x spread over 2^-130 to 2^130 (accurate path, thresholds) | 500 000 |
| | `extreme`: independent exponents over the whole range, subnormals and zeros | 500 000 |
| | `special`: all 726 x 726 pairs of the special values | 527 076 |

Totals: sin 6 000 726, cos 6 000 726, tan 6 000 726, atan2 6 527 076 inputs, all identical to CORE-MATH. The
special values include the branch thresholds (2^-26, 2^-27, 2^-16, 2^31, 2^53 ratio, 2^-920,
2^1022, 2^-96, 0x1.d12ed0af1a27fp-27), multiples of pi/2, the hard cases named in the comments of
the C files and the four inputs of the `exceptions` function of `cos.c`. The explicit results of all
special sin and cos inputs are also in the reference file (`X` lines).

**Mutation check.** One coefficient or table entry was changed at a time and the three
differential tests had to fail (all did unless noted):
`sin` fast path `0.16666666659950335` to `0.1667`; high limb of one `S2u` entry (accurate path of
sin and cos); high limb of `PS[1]`; high limb of one `C2u` entry; one limb of the `1/(2pi)` table;
the atan2 `f2` table; a coefficient of the atan2 rational approximation `P`; a lost carry in
`MulTint`. Changes that cannot change a correctly rounded result were not detected, as expected
(the cos `0.0417` quartic coefficient and the atan2 `0.2` coefficient, which are absorbed by the
error bound `eps` of the fast path; a constant of the unreachable `exceptions` branch; the low
part of pi/2, which is below the rounding).

**Against glibc 2.39 (documentation, reference runner).** The same harness calls the system `libm`
(glibc 2.39, ubuntu-24.04 runner) on the same inputs. Every difference is exactly 1 ulp (maximum
over all sets: 1) and there are no NaN differences.

| Function | Set | Inputs | glibc differs from CORE-MATH |
|---|---|---:|---:|
| sin | bits | 2 000 000 | 1 356 |
| sin | wide4pi | 2 000 000 | 2 681 |
| sin | halfpi | 1 000 000 | 1 396 |
| sin | expsweep | 1 000 000 | 830 |
| sin | special | 726 | 2 |
| cos | bits | 2 000 000 | 1 374 |
| cos | wide4pi | 2 000 000 | 2 704 |
| cos | halfpi | 1 000 000 | 1 323 |
| cos | expsweep | 1 000 000 | 778 |
| cos | special | 726 | 10 |
| tan | bits | 2 000 000 | 2 525 |
| tan | wide4pi | 1 000 000 | 2 477 |
| tan | halfpi | 1 000 000 | 2 488 |
| tan | small | 1 000 000 | 3 626 |
| tan | expsweep | 1 000 000 | 1 502 |
| tan | special | 726 | 6 |
| atan2 | bits | 2 000 000 | 9 |
| atan2 | coord | 1 000 000 | 933 |
| atan2 | variance | 1 000 000 | 257 |
| atan2 | llsq | 1 000 000 | 849 |
| atan2 | ratio | 500 000 | 40 |
| atan2 | extreme | 500 000 | 2 |
| atan2 | special | 527 076 | 146 |

Rates: sin and cos about 0.13% on [-4pi, 4pi] and 0.14% on [-pi/2, pi/2]; tan about 0.25% on [-pi/2, pi/2]
and 0.36% on [-0.2, 0.2]; atan2 about 0.09% on
integer coordinates, 0.085% on LLSQ-like arguments. These are the numbers of the research below
(PR 32) within noise, so the C# agrees with those measurements. Since the C# equals CORE-MATH on
all these inputs, the counts apply to `CoreMath` as well.

**`LLSQ::vector_fit`.** Two checks:
1. The harness evaluates `FCOORD((float)cos(theta), (float)sin(theta))`, `theta = 0.5 * atan2(2 * covar, x_var - y_var)`,
   for 4 000 000 LLSQ-like inputs once with CORE-MATH and once with glibc: `theta` differs as a
   double in 3 280 cases and **the float results differ in 0 cases** (line `F vector_fit` of the
   reference file).
2. The fitting oracle (`tests/native/fitting/harness.cpp`, upstream `linlsq.cpp` with the glibc
   of the runner) serializes the two floats of `vector_fit` again and `FittingDifferentialTests`
   compares them bit for bit with the C# `LLSQ.vector_fit` (21 000 lines, the LLSQ scenarios among them).

Code that keeps the double result (the PDF renderer) will see these 1 ulp differences against glibc;
that is the price of a license-clean, platform independent result.

**`baselinedetect`.** The `tan` of `BaselineRow::SetupOldLineParameters` (the angle of a row baseline) and
of `BaselineBlock::PrepareForSplineFitting` / `FitBaselineSplines` (the skew angle of a block) is a double
that is stored in `float` fields (`TO_ROW::m`, `para_c` and the `gradient` arguments), so a 1 ulp difference
of the double almost never survives. `BaselineDetectDifferentialTests` compares every row and block of the
corpus and of the synthetic skewed pages with the native code (glibc `tan`) by bits; see the test and the
pull request for the number of values that differ because of `tan` (none).

## Research results (permissive alternatives)

The throwaway measurement code is in `tests/native/glibc_double/` on the branch `glibc_double`
(PR 32; `compare.c`, `build.sh`, `expf_cmp.c`, `run_expf.sh`) and is not part of main. All runs used the real glibc 2.39
(`libc6 2.39-0ubuntu8.12`) `libm.so.6` and its loader on an x86-64 CPU with FMA and AVX2, so the
`ifunc` picked the FMA variants, the same as on ubuntu-24.04 CI. Candidates were compiled with
`gcc -O2 -ffp-contract=off` and linked under other names. 8 threads, 100 000 000 inputs per
line, inputs from a fixed seed (splitmix64 of the index).

### 1. Double atan2, sin, cos against permissive candidates

| Candidate | License | Source used | Has |
|---|---|---|---|
| CORE-MATH (correctly rounded) | MIT | `src/binary64/{sin,cos,atan2}/*.c`, mirror `Cactus-proj/core-math` commit `74fcd1094a31` (2026-10-08) of gitlab.inria.fr/core-math/core-math (the Inria site was in maintenance) | sin, cos, atan2 |
| FreeBSD msun | Sun permissive notice | `lib/msun/src` `s_sin.c`, `s_cos.c`, `k_sin.c`, `k_cos.c`, `e_rem_pio2.c`, `k_rem_pio2.c`, `e_atan2.c`, `s_atan.c`; freebsd-src main `b50c2ed4` (these files last changed in `0dd5a560`, 2024-01-28) | sin, cos, atan2 |
| Arm optimized-routines | MIT OR Apache-2.0 WITH LLVM-exception | master `414526d7a129` | no double sin or cos; double atan2 only as the low-accuracy `math/scalar/pa/atan2.c` (documented 2.28 ulp), a different algorithm |

Mismatch = any bit difference of the returned double (NaN against NaN with another payload is
counted separately: 0 for sin and cos, 1 to 17 for CORE-MATH atan2 on NaN inputs). Every
mismatch of CORE-MATH, FreeBSD and glibc `sincos` was exactly 1 ulp, except FreeBSD atan2 on
variance-sized inputs and Arm atan2 (up to 2 ulp).

Tests: (a) argument(s) random 64-bit patterns over the whole range; (b) the ranges Tesseract
uses: sin and cos uniform in [-4pi, 4pi] and in [-pi/2, pi/2] (the range of
`theta = 0.5 * atan2(...)` in `vector_fit`); atan2 of integer coordinates in [-4096, 4095], of
log-uniform "variance-sized" values (1e-3 .. 1e10, random sign), and of `LLSQ`-style arguments
`(2 * covar, x_var - y_var)` computed from 2..40 random integer points of a 4000x4000 page;
(c) special values (+-0, subnormals, inf, nan, 1, pi multiples, huge values, branch thresholds,
plus +-2 ulp neighbours; all pairs for atan2; 400 sin or cos inputs, 1600 atan2 pairs).

| Function | Candidate | (a) random bits | (b) first range | (b) second range | (b) third range | (c) special |
|---|---|---:|---:|---:|---:|---:|
| sin | CORE-MATH | 69 344 | 137 658 ([-4pi,4pi]) | 137 130 ([-pi/2,pi/2]) | | 0 |
| sin | FreeBSD | 1 556 048 | 3 102 130 | 3 122 186 | | 1 |
| sin | glibc `sincos` | 0 | 0 | 0 | | 0 |
| cos | CORE-MATH | 69 151 | 137 135 | 135 756 | | 1 |
| cos | FreeBSD | 1 557 318 | 3 098 521 | 3 091 729 | | 6 |
| cos | glibc `sincos` | 0 | 0 | 0 | | 0 |
| atan2 | CORE-MATH | 589 | 88 340 (coordinates) | 25 534 (variances) | 81 790 (LLSQ-like) | 1 |
| atan2 | FreeBSD | 907 882 | 17 751 904 | 16 961 111 | 19 449 882 | 38 |
| atan2 | Arm `pa` | 1 251 739 | 27 095 323 | 26 111 200 | 27 076 214 | 87 |

Rates: CORE-MATH differs from glibc on about 0.14% of sin and cos inputs in [-4pi, 4pi], about
0.09% of atan2 coordinate inputs and 0.0006% of random-bit atan2 inputs. FreeBSD differs on
about 3.1% (sin, cos) and about 18% (atan2). Arm atan2 on about 27%.

Examples (glibc against the candidate):

- sin(-0x1.c1ca052af2b89p+1): glibc `0x1.7491f3d41a0b8p-2`, CORE-MATH `0x1.7491f3d41a0b7p-2`.
- sin(0x1.0000000000001p+2): glibc `-0x1.837b9dddc1eb4p-1`, FreeBSD `-0x1.837b9dddc1eb3p-1`.
- cos(0x1.921fb54442d19p+0): glibc `-0x1.72cece675d1fcp-53`, CORE-MATH `-0x1.72cece675d1fdp-53`.
- cos(0x1.ffffffffffffep+1023): glibc `0x1.7ffdfb4c5308fp-2`, FreeBSD `0x1.7ffdfb4c5309p-2`.
- atan2(-0x1.4bp+8, 0x1.482p+11): glibc `-0x1.00e3241817991p-3`, CORE-MATH `-0x1.00e324181799p-3`.
- atan2(0x1.2p+6, 0x1.e1ap+11): glibc `0x1.3220bcb75e969p-6`, FreeBSD `0x1.3220bcb75e96ap-6`.
- atan2(0x1.921fb54442d18p+0, 0x1p-1): glibc `0x1.433b8a322ddd3p+0`, Arm `0x1.433b8a322ddd2p+0`.

**glibc 2.39 is not correctly rounded.** CORE-MATH is, and glibc differs from it by 1 ulp on
the rates above. This agrees with the documented values: `sysdeps/x86_64/fpu/libm-test-ulps`
of glibc 2.39 lists `sin: double 1`, `cos: double 1`, `sincos: double 1`; `atan2` has no
`double` line (the glibc test cases found no error), yet the measured differences from the
correctly rounded result show that 1 ulp does occur. The multi-precision slow paths of these
IBM functions were removed in releases before 2.39. So **no permissive candidate reproduces
glibc's double results bit for bit**; only a port of the glibc code does.

**What `vector_fit` can observe.** `LLSQ::vector_fit` returns
`FCOORD((float)cos(theta), (float)sin(theta))`. A 1 ulp double difference changes the float
only when the double lies within 1 ulp of a float rounding boundary, about 2^-29 per mismatch.
Over 100 000 000 LLSQ-like inputs, with the real data flow `theta = 0.5 * atan2(...)`, then
`(float)cos`, `(float)sin`, the float results of CORE-MATH and of FreeBSD were identical to
glibc's in all cases (theta differed as a double in 81 790 and 19 449 882 cases). The 256
inputs of `FCOORD::from_direction` (`(float)cos` and `(float)sin` of `d * pi / 128 - pi`) are
also identical for both. This is evidence, not proof: the expected number of float differences
in 1e8 samples with FreeBSD's atan2 is about 0.03. Code that keeps the double (the PDF renderer,
the `tan` gradient of baselinedetect) would see the double-level differences.

**sincos.** `g++ 11.4 -O2 -ffp-contract=off` on upstream `ccstruct/linlsq.cpp` turns
`FCOORD result(cos(theta), sin(theta))` into one call: `LLSQ::vector_fit` calls `atan2` and
`sincos` (objdump relocations, no `sin` or `cos`). CI has GCC 13.3, whose `cse_sincos` pass does
the same (not run here). glibc 2.39 `sincos` gave exactly the same bits as `sin` and `cos` in
all tests above (0 mismatches in 100 000 000 per test, also for the special values), so a port
or replacement of `sin` and `cos` covers `sincos`. The same applies to
`FCOORD::from_direction` (`cos` then `sin` of one value).

### 2. Arm expf against glibc 2.39 e_expf.c

Arm optimized-routines commit `414526d7a12976a70f882082ed25d8c8752fea35` (master, 2026-12-04,
the commit named in the Logf header), `math/scalar/ha/expf.c` and `math/scalar/ha/exp2f_data.c`,
license MIT OR Apache-2.0 WITH LLVM-exception.

- Code: a diff of `__expf` in glibc 2.39 `sysdeps/ieee754/flt-32/e_expf.c` against Arm `expf`
  shows only: the name, `double_t` instead of `double`, `__glibc_unlikely` instead of
  `unlikely`, `math_narrow_eval` and casts instead of `eval_as_double` and `eval_as_float`,
  and comment wording. Constants, branch thresholds and the order of operations are identical.
- Data: glibc `e_exp2f_data.c` equals the `N == 32` branch of Arm `exp2f_data.c` (`tab`, `poly`,
  `shift`, `invln2_scaled`, `poly_scaled`). Arm also carries tables for N = 8, 16, 64 that
  `EXP2F_TABLE_BITS = 5` does not select.
- glibc's x86-64 FMA variant is the same C file compiled with `-mfma -mavx2` (`e_expf-fma.c`
  includes `e_expf.c`); the fused operations come from the compiler, not from the source.
- Exhaustive check over all 2^32 float bit patterns: Arm `expf.c` compiled with
  `-O2 -mfma -mavx2` (default `-ffp-contract=fast`) equals glibc 2.39 `expf` bit for bit
  (0 mismatches, 0 NaN payload differences). Compiled without FMA it differs on exactly two
  inputs: `0x4202422f` (glibc `0x56fc9f1c`, Arm `0x56fc9f1b`) and `0xc27c65d9` (glibc
  `0x11fa2993`, Arm `0x11fa2992`), the two inputs named in ARCHITECTURE section 6.

So the C# `Expf` (which uses `Math.FusedMultiplyAdd` where the FMA build fuses) was
re-attributed to Arm `expf.c` and `exp2f_data.c` at that commit, as was done for Logf: new
header, `docs/licenses/Arm-expf-MIT.txt` and a `<None Include>` line in the csproj. The glibc
LGPL header no longer applies to that file. Arm also has `exp`, `log`, `pow`, `log2` for double in `math/scalar/ha/` with the
same algorithms as glibc's `e_exp.c` and so on; not verified here.

### 3. Licenses of the sources behind StdAlgorithms and GlibcPrintf

| Port | Translated from | License of the source | Permissive source with the same observable behavior |
|---|---|---|---|
| `std::sort`, `std::nth_element`, heap functions | libstdc++ GCC 13 `bits/stl_algo.h`, `bits/stl_heap.h` (Copyright 2001-2023 FSF) | GPL 3 or later with the GCC Runtime Library Exception 3.1. The files also carry the original HP (1994) and SGI (1996, 1997) permissive notices ("permission to use, copy, modify, distribute and sell this software ... without fee"), but the GNU files are a modified version under the GPL. The exception covers code produced by compiling, not a source translation, so a C# translation is a derivative under GPL 3. | No. `std::sort` and `std::nth_element` are unstable: the order of equal elements depends on the exact algorithm (median-of-3 moved to first, threshold 16, unguarded partition, heap fallback). libc++ and MSVC STL are Apache-2.0 WITH LLVM-exception, but their introsorts differ and order ties differently. A clean-room version from the published introsort description (Musser 1997) that reproduces libstdc++'s choices is the same work as a translation. If the comparators have no ties, or the order of ties is irrelevant, any sort works. |
| `std::stable_sort` | libstdc++ `stl_algo.h` | same as above | Yes. A stable sort has a unique result for a strict weak ordering, so any stable merge sort (own code) gives the same output. |
| `qsort` | glibc 2.39 `stdlib/qsort.c` (Copyright 1991-2024 FSF) | LGPL 2.1 or later | Yes for the result. glibc 2.39 `qsort` is a merge sort (`msort_with_tmp`, indirect for elements over 32 bytes) with a heap-sort fallback only when `malloc` fails, so it is stable and, for a consistent comparator, gives the unique stable permutation; any stable sort is identical. Differences remain only for inconsistent comparators, comparators with side effects (call order), and the malloc-failure path. The caller I checked, `topitch.cpp:686`, sorts floats with a consistent comparator. |
| `GlibcPrintf` (`%g`, `%.9g`) | not translated from glibc: its header describes an independent exact implementation with `BigInteger`, checked against the native build | none inherited from glibc `printf_fp.c` (LGPL); the author should confirm that no glibc text was used | see below |

printf behavior. glibc `printf` for `%f`, `%e` and `%g` converts the exact binary value with
multi-precision arithmetic and rounds it correctly in the current rounding mode. In the default
mode the result is the exact decimal expansion rounded to nearest, ties to even (exact ties
exist: `printf("%.0f", 2.5)` gives `2`, `0.5` gives `0`, `printf("%.2f", 0.125)` gives `0.12`).
C11 7.21.6.1 requires correct rounding only up to `DECIMAL_DIG` digits and allows either
neighbor beyond, but glibc is exact for any precision, so any implementation that is exact and
rounds ties to even produces identical digits. The text layout must be reproduced too: `%g`
picks fixed or exponential form from the decimal exponent after rounding, strips trailing
zeros, writes the exponent with a sign and at least two digits, and prints `inf`, `-inf`,
`nan`, `-nan` (glibc prints `-nan` for a NaN with the sign bit set). Checked on .NET 10:
`ToString("F0")` of 0.5, 1.5, 2.5 gives `0`, `2`, `2`; `ToString("F2")` of 0.125 gives `0.12`;
`"F30"` and `"E20"` give exact digits (`0.1` as `0.100000000000000005551115123126`). So the
digit generation of .NET (MIT) already equals glibc's; only the layout (`E+000`, `NaN`,
`Infinity`) differs, which `GlibcPrintf` handles. Other permissive sources with exact,
ties-to-even output: musl `vfprintf.c` `fmt_fp` (MIT) and the Ryu printf routines (Apache-2.0
or Boost).

### Reproducing

On Linux or WSL with the glibc 2.39 `libc6` deb extracted to `$R` (`usr/lib/x86_64-linux-gnu`):
`tests/native/glibc_double/build.sh WORKDIR` builds `compare` (needs `fbp/` with the FreeBSD
files, `cm/` with CORE-MATH and `arm/math` with Arm optimized-routines; see the header of
`build.sh`), then `"$R/ld-linux-x86-64.so.2" --library-path "$R" ./compare 100000000`.
`run_expf.sh` builds the exhaustive expf comparison. Run time on 8 threads: about 2.5 minutes
and 25 seconds.
