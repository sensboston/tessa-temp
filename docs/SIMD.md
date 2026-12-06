# SIMD float dot product (M6.2)

Files: `src/Tesseract.Managed/Arch/FloatSimdKernels.cs` (kernels and their selection),
`Arch/SimdDetect.cs` (the parameter `dotproduct`), tests in
`tests/Tesseract.Managed.Tests/Arch/FloatSimdKernelTests.cs`.

## Selection

`dotproduct` works as in upstream `SIMDDetect::Update`, and the value is replaced by the method
in use. The same call selects the int8 kernels of M6.1.

| Value | Float sum | int8 matrix |
|---|---|---|
| `generic` | `DotProductGeneric`, the exact sequential sum of the native reference | generic |
| `native`, `std::inner_product` | the same sequential sum | best kernel (bit-equal anyway) |
| `sse` | `Vector128`, 4 lanes, 4 accumulators, no FMA | best kernel |
| `avx`, `avx2` | `Vector256`, 8 lanes, 2 accumulators, no FMA | best kernel |
| `fma` | `Vector256` + `Fma`, 8 lanes, 4 accumulators | best kernel |
| `avx512` | `Vector512` + `Avx512F` FMA, 16 lanes, 2 accumulators | best kernel |
| `neon` | `AdvSimd` FMA, 4 lanes, 4 accumulators (ARM64) | best kernel |
| `auto` (default) | best kernel of the machine: `fma`, `neon`, `avx`, `sse` | best kernel |

A name that this machine cannot run, or an unknown name, gives the upstream warning and the
generic path. `auto` can be overridden for the whole process with the environment variable
`TESSERACT_MANAGED_DOTPRODUCT` (`generic` or a kernel name). The test project sets it to
`generic`, so every test that does not name a kernel keeps the exact reference sum.
`TessBaseApi.Init` applies the parameter (`SIMDDetect::Update`), as upstream. The selection is
process wide, as upstream; before the first `Init` the sum is generic.

AVX-512 is never the default: on the vector lengths of the LSTM (48 to 1000) it is not faster
than FMA and it may lower the clock of the core.

## Determinism and tolerance

A SIMD sum is not bit-equal to the generic one: the additions are done in another order and the
FMA kernels do not round the products. Each kernel is deterministic: the order of the operations
is fixed in the code, the horizontal sums are explicit scalar additions (not `Vector.Sum`), the
tail is added one element at a time, and a fused multiply-add is exact. The same kernel gives the
same bits on every OS, runtime and CPU that has the instruction set. Different kernels give
different bits.

Stated tolerance:

- **One dot product of n terms**: `|simd - exact| <= (n + 8) * 2^-24 * sum(|u_i v_i|)`. This is the
  standard bound of a sum of n products in float. The generic sum has the same bound, so a kernel
  and the generic sum are within twice that of each other. The test checks both on random inputs
  of 0 to 300 and a few larger sizes (small and large values, cancellation, signs only).
- **Layer outputs of a tessdata_best model**: `|simd - generic| / max(1, |generic|) <= 1e-4` for
  every value of every layer (the walk of all nodes of the network from the same input
  tensor). Measured on the corpus (eng, deu, ara, hin best models, blocks and text lines):
  the largest difference is 2.9e-5 (hin, `devatest.png`), typical differences are 1e-6 to 1e-5.
  The outputs of the LSTM layers are in [-1, 1] and the final softmax is in [0, 1].
- **Text**: the text of the greedy/beam decoding of every line is identical for every kernel on
  the whole test set (1100+ characters in the lines, plus the blocks). The API test also runs
  `TessBaseApi` with `dotproduct=<kernel>` on the blocks of the corpus and compares the text with
  `dotproduct=generic`.

The tolerance is a test gate, not a guarantee: a line whose best and second best paths are
within 1e-5 of each other in the beam search can in principle change its text. The reference of
the differential tests stays native with `dotproduct=generic`.

## Speed

Measured with `TESS_SIMD_BENCH=1` (the test `Speed`), Core i7-6700HQ (AVX2, FMA, no AVX-512),
.NET 10, Release. Per dot product, ns:

| n | generic | sse | avx2 | fma |
|---:|---:|---:|---:|---:|
| 48 | 47 | 12 | 10 | 12 |
| 128 | 156 | 23 | 17 | 16 |
| 256 | 332 | 41 | 28 | 22 |
| 432 | 604 | 122 | 74 | 64 |
| 1024 | 1334 | 151 | 92 | 69 |

`RecognizeLine` with a tessdata_best model, ms per line image:

| Image | generic | sse | avx2 | fma |
|---|---:|---:|---:|---:|
| eng `trainingtimes.tif` | 31 | 14.5 | 13.0 | 13.7 |
| eng `deslant.tif` | 38 | 10.1 | 8.7 | 8.0 |
| hin `devatest.png` | 86 | 26.6 | 21.9 | 20.8 |

Reproduce: `TESS_SIMD_BENCH=1 TESS_CORPUS_DIR=artifacts/corpus dotnet test tests/Tesseract.Managed.Tests -c Release -f net10.0 --filter FloatSimdKernelTests.Speed --logger "console;verbosity=detailed"`.

## Batched input part of the LSTM gates (M6.3)

Each time step of an LSTM layer computes `W * [x_t, feedback, h_(t-1), 1]` for every gate. The `x_t`
part does not depend on the recurrence, so `LSTM.Forward` can compute `W_x * x_t` for a block of 32
time steps first (one pass over the weights of a gate for the block) and add only `W_h * h_(t-1)` in
each step. It is switched by `LSTM.BatchInputs` (internal, **off by default**, see the result below).

- int8 (tessdata_fast, needs an int8 SIMD kernel, the input width must be a multiple of 4): the partial
  sums of both parts are int32 (`IntSimdKernels.PartialSums` and `RunFrom`), added together with the
  bias before the single conversion to float and scaling. The integer is the same as in the step by step
  code, so the result is bit-equal for every kernel. The int8 source vector is built as before: the
  input part is the int8 copy of the input, the recurrent part is `FloatToInt8` of the previous output.
- float (tessdata_best, a SIMD dot product kernel): the sum is split, `(x part + h part) + bias`, so
  the order of the additions differs from the kernel's own sum; the tolerance above applies. With
  `dotproduct=generic` (or `native`, `std::inner_product`) the code never takes this path: the sequential
  sum of upstream is kept, bit-exact.
- 2-D layers and softmax layers use the same split (the input part is always the first `ni` values).
  The 2-D state, the maxpool of the forget gates and the row ends are untouched.

Tests: `FastModelsBatchedInt8LstmIsBitEqualToStepByStep` (every available int8 kernel, text and every
layer output bit-equal to the step by step path), `BestModelsBatchedFloatLstmIsWithinTheToleranceAndTextEqual`
(every float kernel against the generic sum: text equal, layers within 1e-4; measured largest difference
2.9e-5).

Result: no speed-up on the measured machine. The weights of a fast model (up to 270 KB per layer) fit
the L2 cache, so reading them once per block instead of once per step saves nothing, and the split
adds a second kernel call per gate and step. The float weights are bigger (up to 2 MB per layer, read
from L3) but the input part is only about 20-30 percent of them (`ni` 96, `ns` 384 in the largest
layer); the recurrent part cannot be batched. LSTM layer time and `RecognizeLine` time, ms per line,
Core i7-6700HQ, .NET 10, `dotproduct=fma`, int8 AVX2, best of 7 rounds, `TESS_LSTM_BENCH=1`:

| Model, image | LSTM step | LSTM batched | RecognizeLine step | RecognizeLine batched |
|---|---:|---:|---:|---:|
| fast eng `trainingtimes.tif` | 0.64 | 0.70 | 8.50 | 8.54 |
| fast eng `deslant.tif` | 1.29 | 1.35 | 3.85 | 4.05 |
| fast ara `arabic.tif` | 4.46 | 4.83 | 8.25 | 8.79 |
| fast hin `devatest.png` | 4.39 | 4.62 | 12.01 | 11.66 |
| fast deu `eurotext.tif` line | 10.98 | 11.20 | 20.40 | 20.31 |
| best eng `trainingtimes.tif` | 3.46 | 3.82 | 11.37 | 11.22 |
| best eng `deslant.tif` | 5.99 | 6.63 | 7.64 | 8.32 |
| best ara `arabic.tif` | 18.43 | 20.64 | 22.70 | 24.76 |
| best hin `devatest.png` | 12.41 | 14.24 | 19.51 | 20.84 |
| best deu `eurotext.tif` line | 46.85 | 55.51 | 63.10 | 72.49 |

A profile of the layers shows where the time is: for the fast models the gate products are at most about
40 percent of the LSTM time (timers around each gate call, which add some overhead); the rest is the table based `Tanh` and `Logistic` (scalar, 5 per output
and step), the `FloatToInt8` conversions and the copies. A register-blocked kernel (several time steps
per weight load) could save about a sixth of the input part of the int8 products at best. More promising
are vectorizing the activation functions (the same IEEE operations, so still exact) and batching
several lines per forward pass (M6.4), where the recurrent part becomes a matrix product too.

Reproduce: `TESS_LSTM_BENCH=1 TESSERACT_MANAGED_DOTPRODUCT=fma TESS_CORPUS_DIR=artifacts/corpus dotnet test tests/Tesseract.Managed.Tests -c Release -f net10.0 --filter FloatSimdKernelTests.LstmBatchSpeed --logger "console;verbosity=detailed"`.
