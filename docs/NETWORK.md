# M1.5 - the network graph

Reference: Tesseract tag 5.5.5, commit
`4292f6890aa86ef64eba32090358f40f69dd6d28`.

## Ported

- `network.h/.cpp`: `NetworkType`, `NetworkFlags`, `TrainingState`, `kTypeNames`,
  the constructors and accessors, `InputShape`/`OutputShape` defaults,
  `SetEnableTraining`, `SetNetworkFlags`, `SetRandomizer`, `SetupNeedsBackprop`,
  `XScaleFactor`/`CacheXScaleFactor`, `getNetworkType` and `CreateFromFile` (the
  factory that reads the common header and dispatches to the layer `DeSerialize`).
- `plumbing.h/.cpp`: the stack, `AddToStack` (with the upstream `ASSERT_HOST`
  dimension checks, reported as `TessErrorException`), `EnumerateLayers`,
  `GetLayer`, `LayerLearningRate` (the `strtol` parsing of layer ids),
  `DeSerialize` with the child dimension checks and the layer-specific learning
  rates that `NF_LAYER_SPECIFIC_LR` adds to the stream.
- `series`, `parallel`, `reversed`: `OutputShape`, `spec`, `SetupNeedsBackprop`,
  `XScaleFactor`, `CacheXScaleFactor`, `SetNetwork`.
- `input`, `convolve`, `reconfig`, `maxpool`, `dropout`, `fullyconnected`, and the
  structure of `lstm` (constructor, `DeSerialize`, `OutputShape`, `spec`,
  `SetEnableTraining`): everything `CreateFromFile` needs to build the graph of a
  model, with every load-time validation of the pinned upstream (negative or
  overflowing Convolve and Reconfig parameters, invalid dropout rate or
  dimension, weight matrix dimensions of a fully connected layer, the `na`/`ns`
  consistency, the gate dimensions and the softmax of an LSTM, empty or
  single-child stacks).
- `lstmrecognizer.h/.cpp`, the loading half: `Load` (without the dictionary),
  `DeSerialize` (network, inline or separate charsets, the recognizer header
  with the `null_char` range check), `LoadCharsets`, `LoadRecoder` (recoder or
  pass-through), the accessors, `IntInput` with `FirstWeightsAreFullyConnected`,
  `EnumerateLayers`, `GetLayer`, `GetLayerLearningRate`.
- `Dropout::spec` prints the rate with `%g`; `GlibcPrintf.FormatG` generalizes the
  existing `%.9g` formatter to any precision so the spec string equals the native
  one on every platform (`Do0.333333,2`, `Do1e-05`, `Do0.00012345,2`).

`Forward` is declared on `Network` with the upstream signature. M1.6 implements inference
forward for all non-LSTM layers; M1.7 adds `LSTM::Forward` (see "M1.7 - LSTM forward" below).

## Deliberately not ported

- Training and network building: `InitWeights`, `RemapOutputs`, `ConvertToInt`,
  `Update`, `CountAlternators`, `Backward`, `SplitAt`, `AppendSeries`,
  `ScaleLayerLearningRate`, `SetLayerLearningRate`, `LSTMRecognizer::Serialize`,
  `SetIteration`, `ScaleLearningRate`. The `SetEnableTraining(TS_ENABLED)`
  transition of a frozen `FullyConnected` or `LSTM` calls `InitBackward` upstream
  to turn a recognizer back into a trainer; the port throws
  `NotSupportedException` there instead of silently skipping the allocation.
- `Serialize` of every layer: models are not written. The tests that upstream
  writes with `Serialize` (`plumbing_test.cc`, `plumbing_dimensions_test.cc`,
  `lstm_nullchar_test.cc`) build the same bytes with the test-side
  `NetworkWriter`.
- `NT_TENSORFLOW`: as upstream, `CreateFromFile` reports "Unsupported TensorFlow
  model" and fails. There is no `TFNetwork`.
- `DebugWeights`, `DisplayForward`, `DisplayBackward`, `PrintW`, `PrintDW` and the
  ScrollView members: `GRAPHICS_DISABLED` debug display.
- `LSTMRecognizer::LoadDictionary`, `RecognizeLine`, `LabelsFromOutputs` and the
  decoding helpers: M1.8 and M2. `Load` with a non-empty language is rejected
  until the dictionary exists, so no caller runs without the dictionary that
  upstream would have loaded.
- `Input::PrepareLSTMInputs` and `PreparePixInput`: image preparation, M1.8.

## Serialized layout

`CreateFromFile` reads, in this order: `int8` type (0 means a type name string
follows, looked up in `kTypeNames`; an unknown name fails), `int8` training (1 is
`TS_ENABLED`, anything else `TS_DISABLED`), `int8` needs_to_backprop, `int32`
network_flags, `int32` ni, `int32` no, `int32` num_weights, string name, then the
layer-specific data. A negative ni, no or num_weights fails before the layer is
constructed. The layer `DeSerialize` functions recompute `no` from the
serialized parameters (Convolve, Reconfig, Maxpool, Dropout) or check it against
the weights (FullyConnected, LSTM); a Plumbing recomputes ni and no from its
children. A model with `NF_LAYER_SPECIFIC_LR` carries one float per child after
the children of every container, which the port reads to stay in step with the
stream even though learning rates are training data.

After the graph, the "lstm" component of a traineddata file holds the recognizer
header: the unicharset inline (only if the file has no separate unicharset and
recoder components), the network string, `int32` training_flags,
training_iteration, sample_iteration, null_char, `float` adam_beta,
learning_rate, momentum, then the recoder (inline case). `null_char` must be in
`[0, NumOutputs())` and the recoder code range must not exceed `NumOutputs()`.

## Tests and CI

`tests/native/network/graph.cpp` links the unchanged upstream classes (with
`-fno-access-control` to read their private members) and writes:

- `network-models.txt`: for each of the 12 corpus models, the recognizer header
  fields and a walk of the loaded graph with one `LAYER` line (type, name, ni,
  no, num_weights, flags, training, backprop, `spec()`, `XScaleFactor()` and the
  layer-specific members) and one `SHAPE` line (`InputShape()` fed through
  `OutputShape()` the way the containers do it) per layer, 13 layers per model.
- `network-synthetic.txt` and `synthetic/*.bin`: 53 networks built with the
  upstream constructors and written with the upstream `Serialize`, covering
  every layer type and every `spec` branch, int and float weights, training on
  and off, `NF_ADAM`, layer-specific learning rates and nested containers.
- `oracle/<set>/<lang>.network.txt`: `tessdump network` of the oracle binary,
  the root spec and the serialized weight count of every model.

`NetworkGraphTests` loads every model with `Network.CreateFromFile` and
`LSTMRecognizer.Load`, and every synthetic network from its `.bin`, and compares
the managed walk (`NetworkWalker`, kept in sync with the harness) line by line.
The synthetic networks must consume their stream exactly and fail at every
truncation. `ModelWeightMatrixTests` now locates the weight matrices through the
real graph; the temporary graph reader of M1.3 is gone. `NetworkLayerTests`
checks the constructors, specs and shapes without files. `PlumbingDimensionsTests`
and `PlumbingTests` are the upstream tests; `LstmNullCharTests` patches the
`null_char` field of `tessdata_fast/eng.traineddata` as the upstream test does,
and `CorruptedNetworkTests` exercises the remaining load-time checks with
hand-built streams.

`tools/reference/160-network-reference.sh` builds the harness, runs it on the
corpus models and `tessdump network`, and publishes `network-reference`
(docs/CI.md); the test job exports `TESS_NETWORK_REFERENCE`. Missing reference
data fails in CI; without the variable the differential tests return locally.
All tests run on Ubuntu, Windows and macOS for net8.0 and net10.0.

## M1.6 - inference forward

Implemented forward propagation for `Input` (prepared `NetworkIO` only), `Convolve`,
`Maxpool`, `Reconfig`, inference-mode `Dropout`, `FullyConnected`, `Series`, `Parallel`, and
`Reversed`. Fully connected layers use the generic row dot products and int8 matrix-vector
path, with the upstream activation tables and softmax. Intermediate vectors are leased from
`NetworkScratch`; the time-step loop does not allocate arrays.

`Parallel` runs its children against the same input and packs their output features in child
order, including the `NT_PAR_2D_LSTM` container layout. `Reversed` supports x reversal, y
reversal, and x/y transpose. `Input::PrepareLSTMInputs` and `Input::PreparePixInput` remain
M1.8 image-preparation work.

Backward propagation, training-only activation storage, diagnostics and graphics remain out
of scope. Recognition `Convolve` padding requires the network's shared `TRand`, as it does
upstream. Series asserts `stack_size > 1` as upstream does, and `Parallel` runs the
`NT_PAR_2D_LSTM` children into separate results and packs them afterwards, as upstream does.

### M1.6 verification

- `tests/native/network/forward.cpp` (built by `tools/reference/200-network-forward-reference.sh`,
  published as `network-forward-reference`, `TESS_NETWORK_FORWARD_REFERENCE`) builds 67 networks
  without LSTM layers with the upstream constructors: Input, Convolve, Maxpool, Reconfig, Dropout,
  FullyConnected with all eight activations in float and int8 weights, Series of two to five
  layers and nested, Parallel (plain, replicated, `NT_PAR_RL_LSTM`, `NT_PAR_UD_LSTM`,
  `NT_PAR_2D_LSTM`) and the three Reversed kinds. Each is written with the upstream `Serialize`,
  reloaded, and run with the real `Forward` on random inputs (the LCG of `tests/native/stdalgo`)
  of several shapes: one image, a ragged batch of two images, a height 1 line, a small image; float
  and int8 inputs; scratch in float and int mode. Every node of the graph is run in its own right
  with the input it gets from its parent and its output written bit for bit with the header.
  `NetworkForwardDifferentialTests` loads the same bytes and compares all 2,249 tensors of the 866
  cases.
- `LstmForwardTraceTests` takes the generic-dotproduct traces of `180-lstm-forward-reference.sh`
  (48 model-line pairs), loads each model and runs every node without an LSTM below it (Input,
  Convolve, Maxpool, FullyConnected, and the Series `[Convolve FullyConnected]`) on the recorded
  output of the layer that feeds it, with the generator seeded as `SetRandomSeed` does. The outputs
  must be equal to the recorded ones, header included.
- Upstream facts the harness respects: a network input needs a stride map (`Resize(src)` of an
  `NetworkIO::Resize2d` input is empty), Maxpool and Reconfig need an image at least as large as
  the scale, an int8 softmax layer asserts on float input, and the children of a Parallel must agree
  on the mode of their output.

## M1.7 - LSTM forward

`LSTM::Forward` and `ResizeForward` of `lstm/lstm.cpp` for `NT_LSTM` (1-D and 2-D),
`NT_LSTM_SUMMARY`, `NT_LSTM_SOFTMAX` and `NT_LSTM_SOFTMAX_ENCODED`, with float and int8 gate
weights: the five gate computations (CI, GI, GF1, GO and, in 2-D, GFS) with the tanh and logistic
tables, the forget gate max-pool of the 2-D mode (`which_fg_`), the state clip at 100, the output
`FuncMultiply<HFunc>`, the rotating `states` / `outputs` buffers of the y direction, the internal
softmax `FullyConnected` (int8 through `int_output`) and `CodeInBinary`. All vectors are leased
from `NetworkScratch`; the time step loop allocates nothing. Not ported: the IsTraining parts
(`state_`, `node_values_`), the OpenMP sections (the gates run serially, which changes no value),
the debug display, `Backward`, the update functions. The SIMD int matrix is not ported (M6), as for
`FullyConnected`.

### M1.7 verification

- `forward.cpp` builds 39 more networks with LSTM layers (every type, 1-D / 2-D, float / int8,
  wide and tiny sizes, encoded softmax with `no` 1, 2, 8, 11, 75, and the containers `Series`,
  `NT_PAR_RL_LSTM`, `NT_PAR_UD_LSTM`, `NT_PAR_2D_LSTM`, the three Reversed kinds, model-like
  stacks); the same test compares all tensors.
- `LstmForwardTraceTests.EveryLayerEndToEndMatchesNativeTraces` runs every model-line pair of the
  trace archive from the recorded network input through the whole managed network. The output of
  every node (LSTM layers, containers, leaves, the root) is compared with the recorded one, header
  included. No recorded tensor below the root is used as an input: the child of a Series gets the
  managed output of the previous child, the children of a Parallel the managed input, the child
  of a Reversed the reversed managed input.
