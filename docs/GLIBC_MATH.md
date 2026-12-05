# libm calls in the LSTM build

Upstream 5.5.5, `DISABLED_LEGACY_ENGINE=ON`. Searched `src/api`, `ccmain`, `ccstruct`, `ccutil`,
`dict`, `lstm`, `textord`, `wordrec`, `arch`. Legacy files are those of `TESSERACT_SRC_LEGACY` in
`cmake/SourceLists.cmake`. "Ported" means a C# file for the code exists on main today.
Exact operations (`sqrt`, `fabs`, `floor`, `ceil`, `fmod`) are not listed; `%` on `double` in C#
is `fmod` and is exact.

## Double precision

| Function | Upstream call | In LSTM build | Ported |
|---|---|---|---|
| atan2 | `ccstruct/linlsq.cpp:254` (`LLSQ::vector_fit`) | yes | yes (`CCStruct/LLSQ.cs`) |
| cos, sin | `ccstruct/linlsq.cpp:255` | yes | yes |
| cos, sin | `ccstruct/points.cpp:129-130` (`FCOORD::from_direction`, 256 distinct inputs) | yes | no (`angle_from_direction` is ported) |
| atan2, cos, sin | `api/pdfrenderer.cpp:278-282` (`AffineMatrix`) | yes (PDF renderer) | no |
| tan | `textord/baselinedetect.cpp:82,566,578,611` | yes | no (M3.10) |
| cos, sin | `textord/baselinedetect.cpp:491,653` | yes | no (M3.10) |
| pow | `ccutil/scanutils.cpp:180` (`pow(10.0, exponent)`, float parsing) | yes | no (`ScanUtils.cs` has no `pow` yet) |
| exp | `ccmain/applybox.cpp:264` (`exp(1.0)`, a constant GCC folds) | yes | no |
| log | `ccutil/qrsequence.h:35` (`log(N) / log(2.0)`) | header used only by `osdetect.cpp` | no |
| asin, pow, log | `wordrec/chop.cpp:122`, `wordrec/associate.cpp:128`, `wordrec/language_model.cpp:46-47,1428` | no, legacy | no |
| log | `ccmain/osdetect.cpp:423` (argument is `float`, so `logf`) | no, legacy | no |

## Single precision

| Function | Upstream call | In LSTM build | Ported |
|---|---|---|---|
| expf | `lstm/functions.h:231`, `lstm/networkio.cpp:32` | yes | yes (`Expf`) |
| logf | `lstm/networkio.cpp:583` | yes | yes (`Logf`) |
| atan2f | `ccstruct/points.h:101,238` | yes | yes (`Atan2f`) |
| expf | `wordrec/language_model.h:113` | no, legacy | no |
| log2f | `wordrec/language_model.cpp:987` | no, legacy | no |
| powf, logf | `lstm/weightmatrix.cpp:33,581-582,639` (Adam and weight histogram, training) | no, training | no |

So today only `atan2`, `sin` and `cos` of `LLSQ::vector_fit` are reached by ported code, and no
float function is missing for ported code. `tan` and `sin`/`cos` (baselinedetect), `pow`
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
