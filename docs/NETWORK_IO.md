# M1.4 - tensor storage and indexing

Reference: Tesseract tag 5.5.5, commit
`4292f6890aa86ef64eba32090358f40f69dd6d28`.

## Ported

- `static_shape.h`: dimensions, loss type, shape assignment, model deserialization.
- `stridemap.h/.cpp`: all operations and all Index methods. Index is a value type
  with inline coordinates, so copying or advancing an index allocates nothing.
- `networkio.h/.cpp`: contiguous float and signed int8 storage, all resize variants,
  zeroing, float/int8 timestep reads and writes, partial copies, random padding,
  max pooling, normalization, reversal/transpose, packing/unpacking, array
  transpose, addition/subtraction, clipping, function multiplication, combined
  outputs and recognition/decoder scoring helpers.
- `networkscratch.h`: separate float/int pools, reusable vector and zeroed matrix
  storage, and the thread-safe stack with out-of-order returns. IO, FloatVec and
  GradientStore are disposable value-type leases. An active lease must not be
  copied. Capacity is retained by the owning NetworkScratch; it is not global.
- The storage subset of `GENERIC_2D_ARRAY` from `ccstruct/matrix.h`: contiguous
  rows, logical dimensions separate from capacity, end padding, resize and clear.
  Generic2DArray does not add alignment gaps between rows.
- `GlibcMath.Logf`: the Arm algorithm and constants shared with glibc 2.39, with
  explicit double FMAs matching the reference build. The Arm source is available
  under MIT, so this addition does not introduce an LGPL dependency. Attribution
  and the MIT license are in `docs/licenses/Arm-logf-MIT.txt`.

The pinned upstream has `ReduceWidthTo1`, not `ReduceOutputHeight`. Height
reduction is represented by transpose, width reduction, transpose. No new
behavior is added under a name absent from the pinned files.

## Deliberately not ported

- NetworkIO `MaxpoolBackward`, `AnySuspiciousTruth`, `ComputeCombinerDeltas` and
  the derivative `FuncMultiply3`, `FuncMultiply3Add`, `Func2Multiply3` variants:
  backward/training only. GradientStore provides storage, not training code.
- StaticShape `Serialize` and `Print`: model writing and diagnostic output.
- NetworkIO `ToPix` and `Print`: debug visualization/output, not recognition.
- The rest of Generic2DArray: callers outside this milestone are not introduced.
- No WeightMatrix code is ported. The native harness links its upstream source
  only because it owns TransposedArray's virtual destructor.

## Numerical and storage details

`WriteTimeStepPart` dispatches through M1.2's `SimdDetect.FloatToInt8Vector`.
`SetPixel` uses a scale of 128 before clipping, while timestep writes use 127.
`EnsureBestLabel` retains upstream's double constants and float assignments.
All transcendental operations are through CCUtil/GlibcMath, never platform log.

Several surprising behaviors are intentional and tested:

- SetStride appends batch dimensions. It does not clear the existing dimensions.
  The maximum height and width are computed from the new pairs only.
- CopyAll copies only the float matrix, even when both IOs are in int8 mode.
- AddAllToFloat asserts that both arguments are float, despite the header's
  comment about converting int8 sources.
- CopyPacking clears the tail starting at feature zero, not feature_offset.
- Resize2d creates an empty stride map, unlike ResizeToMap.
- ResizeNoInit makes no promises about valid elements after capacity growth;
  native snapshots never read uninitialized memory. Padding outside valid image
  positions is checked explicitly, including after resizing reused storage.

FromPix/FromPixes consume 8-bit grey or 32-bit RGB Pix objects, exactly as upstream.
The caller converts 1-bit images with Leptonica's ConvertTo8(false), as upstream
`Input::PreparePixInput` does. Image input preserves histogram percentiles from
`STATS::ile`, clipping, batch padding, 1-D vertical strips and seeded noise.

## Tests and CI

All six upstream tests from `stridemap_test.cc` and `networkio_test.cc` execute.
Upstream compiles their bodies only with TensorFlow; the port uses the same
row-major fixture values and expected arrays without TensorFlow. No test is
omitted for training.

The native harness calls the real upstream implementations. CI verifies the
source commit before compiling. It uses the oracle's Leptonica 1.87.0 and
`FAST_FLOAT`, `-ffp-contract=off`, generic dot products and no graphics. It emits
all matrix elements after each operation, floats as int32 bits and int8 as values.
The replay also compares forward/backward indices, dimension maxima, IsLast,
IsValid and positive/negative offsets at every position.

There are 128 seeded operation scenarios (64 LCG seeds, float and int8), plus
86 image scenarios: three complete corpus images in both representations and
three shape modes, twelve synthetic grey/RGB images (including widths 1 and 2,
constant images and random padding), and two variable-size batched image cases.
The reference also contains 100,000 logf inputs and six certainty boundary cases.
Snapshot counts are printed in the reference CI log.

Corpus images are HelloGoogle.tif, devatest.png and phototest.tif. The test reads
these through Leptonica.Managed, including the 1-bit to 8-bit conversion before
FromPix. There is no native dependency in the managed library or tests.

`networkio-reference` is a per-run artifact. The test job must download it and
set `TESS_NETWORKIO_EXPECTED`; missing reference data fails in CI. Without that
environment variable the differential test returns locally. Corpus-free unit,
edge, scratch concurrency and zero-allocation tests run in kernels on Ubuntu,
Windows and macOS for net8.0 and net10.0. No corpus or native oracle is needed
by those kernel tests.
