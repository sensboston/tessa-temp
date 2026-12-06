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


## Tried and rejected: batching W_x*x over time steps (M6.3)

Each LSTM time step computes `W * [x_t, feedback, h_(t-1), 1]` for every gate. The `x_t` part does not
depend on the recurrence, so it was computed for blocks of 32 time steps at once (int8: int32 partial
sums added to the recurrent part before the single scaling, bit-equal to step by step for every
kernel; float with a SIMD kernel: split sum within the tolerance above). It was correct but gave no
gain, so the code was removed.

LSTM layer time and `RecognizeLine` time, ms per line, Core i7-6700HQ, .NET 10, `dotproduct=fma`,
int8 AVX2, best of 7 rounds:

| Model, image | LSTM step | LSTM batched | RecognizeLine step | RecognizeLine batched |
|---|---:|---:|---:|---:|
| fast eng `trainingtimes.tif` | 0.64 | 0.70 | 8.50 | 8.54 |
| fast ara `arabic.tif` | 4.46 | 4.83 | 8.25 | 8.79 |
| fast deu `eurotext.tif` line | 10.98 | 11.20 | 20.40 | 20.31 |
| best eng `deslant.tif` | 5.99 | 6.63 | 7.64 | 8.32 |
| best ara `arabic.tif` | 18.43 | 20.64 | 22.70 | 24.76 |
| best deu `eurotext.tif` line | 46.85 | 55.51 | 63.10 | 72.49 |

Why: the weights of the fast models (up to 270 KB per layer) fit the L2 cache, so reading them once per
block saves nothing, and the split adds a second kernel call per gate and step. The best models are
dominated by the recurrent part (`ni` 96, `ns` 384 in the largest layer), which cannot be batched over time.

Profile finding: in the fast models the gate products are at most about 40 percent of the LSTM time
(measured with timers around each gate call, which add overhead). The rest is the table based `Tanh` and
`Logistic` (scalar, 5 per output and step), the `FloatToInt8` conversions and the copies.

Measure with `TESS_LSTM_BENCH=1 TESS_CORPUS_DIR=artifacts/corpus dotnet test tests/Tesseract.Managed.Tests -c Release -f net10.0 --filter FloatSimdKernelTests.LstmSpeed --logger "console;verbosity=detailed"`
(set `TESSERACT_MANAGED_DOTPRODUCT=fma` to measure the SIMD float kernel; the test process uses the generic sum otherwise).

## Vector activations and cell update (M6.3 follow-up)

The table based `Tanh` and `Logistic`, `FloatToInt8Vector`, `MultiplyVectorsInPlace`,
`MultiplyAccumulate` and `ClipVector` have `Vector128/256` versions (`Lstm/FunctionsSimd.cs`).
Every element goes through exactly the same IEEE single operations as the scalar code (separate
multiply and add, the same truncated table index, the sign handled with a select on `x < 0`), so
they are bit-equal to the scalar code for every input and are used for every `dotproduct` value,
also `generic`. The table values are read with scalar loads (a gather needs `unsafe`). The scalar
functions stay as the reference: `FunctionsSimdTests` compares every helper with them on negative
zero, every table boundary and its neighbours, huge, tiny and denormal values, rounding ties and
lengths 0 to 40; the bit-exact native comparisons are unchanged.

LSTM layer time and `RecognizeLine` time, ms per line, Core i7-6700HQ, int8 AVX2, best of 7 rounds
(`LstmSpeed`), before / after:

| Model, image | dotproduct | LSTM | RecognizeLine |
|---|---|---:|---:|
| fast eng `trainingtimes.tif` | generic | 0.63 / 0.39 | 8.56 / 8.40 |
| fast eng `deslant.tif` | generic | 1.19 / 0.65 | 3.98 / 3.17 |
| fast ara `arabic.tif` | generic | 4.40 / 2.62 | 9.15 / 6.58 |
| fast hin `devatest.png` | generic | 4.57 / 2.64 | 12.50 / 9.51 |
| fast deu `eurotext.tif` line | generic | 10.25 / 5.81 | 19.71 / 14.62 |
| best eng `deslant.tif` | fma | 5.67 / 5.15 | 7.50 / 6.98 |
| best ara `arabic.tif` | fma | 18.04 / 16.69 | 22.28 / 20.51 |
| best hin `devatest.png` | fma | 12.73 / 11.65 | 19.08 / 17.97 |
| best deu `eurotext.tif` line | fma | 44.66 / 38.74 | 60.73 / 53.96 |
| best deu `eurotext.tif` line | generic | 255.39 / 244.17 | 280.55 / 268.09 |
