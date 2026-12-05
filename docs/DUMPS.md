# Oracle dumps

The managed port is checked stage by stage against the native oracle
(`docs/ORACLE.md`). A *dump* is the state of the native engine at one place of
the pipeline, written as a text file both sides can compare. This document
specifies the dump points of **M0.3**: the component directory of a
`.traineddata` file, the loaded unicharset and the loaded recoder. Later
milestones add dump points (thresholded image, layout, layers, beam search) in
the same way; the section "Adding a dump point" below is the recipe.

Two things write dumps, and they share one implementation:

- the **dump points** in the patched native build, controlled by the
  `TESS_DUMP_DIR` environment variable, which the engine writes while it runs;
- the **`tessdump` tool** of the oracle archive, which prints one dump on
  demand, without needing the engine to be driven by an image.

Both call the same functions in `src/ccutil/tessdump.{h,cpp}`, which
`oracle/patches/0001-tess-dump.patch` adds to Tesseract. There is exactly one
definition of each format, so the tool and the dump points cannot drift apart.

## 1. The patch

`oracle/patches/0001-tess-dump.patch` applies to the pinned Tesseract 5.5.5
(`4292f68`) from its source root, is applied by `oracle/build.sh` before
configure, and adds:

| File | Change |
|---|---|
| `src/ccutil/tessdump.h`, `src/ccutil/tessdump.cpp` | new; the dump formats |
| `cmake/SourceLists.cmake` | the two files in the library source and header lists |
| `src/ccutil/tessdatamanager.{h,cpp}` | keeps the header offset table (`component_offsets()`, `num_header_entries()`) |
| `src/ccmain/tessedit.cpp` | dump point after the model is loaded |
| `src/api/baseapi.cpp` | dump point in `TessBaseAPI::Threshold` |

The patch never changes engine behavior. Every value comes from a `const`
accessor; a dump that fails to write prints one line on stderr and is
otherwise ignored. With `TESS_DUMP_DIR` unset or empty, nothing is written and
no code path is taken that does not exist upstream.

`TessdataManager` does not keep the offset table of the file it read, and its
own `Directory()` computes offsets from the component sizes starting at
`24 * 8 = 192` instead of `4 + 24 * 8 = 196`. The patch keeps the table as it
was read, so the dump reports the true byte offsets of the file.

To check the patch alone:

```sh
git clone --depth 1 --branch 5.5.5 https://github.com/tesseract-ocr/tesseract.git /tmp/t
git -C /tmp/t apply --check --verbose oracle/patches/0001-tess-dump.patch
```

## 2. `TESS_DUMP_DIR`

```sh
TESS_DUMP_DIR=/tmp/dumps artifacts/oracle/bin/tesseract \
  artifacts/corpus/pages/phototest.tif stdout \
  --tessdata-dir artifacts/corpus/models/tessdata_fast -l eng --oem 1 --psm 6
```

Layout:

```text
$TESS_DUMP_DIR/
  tessdata_fast/                 model set: the directory the .traineddata came from
    eng/                         language code
      tessdata.txt               component directory
      unicharset.txt             unicharset
      recoder.txt                recoder
  phototest.tif.binarized.pnm    binarized image, one per processed image
```

The model set level keeps `tessdata_fast/eng` and `tessdata_best/eng` apart;
without it, the second model file would overwrite the first. The directory is
the name of the directory the `.traineddata` file was loaded from, with every
character outside `[A-Za-z0-9._+-]` replaced by `_`.

Dumps of a multi-language run (`-l eng+deu`) are written for every loaded
language, into its own `<language>/` directory.

## 3. Formats

Every file starts with a format line `tessdump 1 <kind>`. The `1` is the
format version (`kTessDumpFormat`): bump it when a file gains, loses or
reorders fields, so a managed test can reject a dump of another version. The
rest of the header is `key<TAB>value` lines, then one `columns<TAB>...` line
naming the fields of every data row, then the rows. All fields are separated by
single tabs; the last field of a row is followed by `\n`.

Escaping: a string field may not contain a raw tab, newline, carriage return,
backslash or control byte. Those bytes are written as `\t`, `\n`, `\r`, `\\`
and `\xNN`; a literal backslash becomes `\\`. Printable UTF-8 is written as
is, so a unichar stays readable. A field that has no value is `-`.

Floats are written with `%.9g`, which is enough to read the same `float` back,
and never with a locale-dependent format.

The `builder` line records `TESSERACT_VERSION_STR` of the build.

### 3.1 `tessdata.txt` — component directory

```text
tessdump 1 tessdata
source	path/of/the/file.traineddata
file_size	4113088
num_entries	24
swap	0
version	4.00.00alpha:eng:synth20170629
builder	5.5.5
index	suffix	offset	length	present	sha256
0	config	-1	0	0	-
...
17	lstm	196	401636	1	78637462a335f887f7acc052f34fc5bf60c8015908352587e638a69ea4ca2756
...
23	version	4113058	30	1	cf95d9a22facbcde050f9bf57150823fbfe98addfd8aba4f7e52a699bc442f74
```

| Field | Meaning |
|---|---|
| `source` | the file the manager was initialized from |
| `file_size` | its size in bytes, `-` if it cannot be read |
| `num_entries` | entry count declared by the file header |
| `swap` | 1 when the bytes of the file are in the other byte order |
| `version` | `TessdataManager::VersionString()`, the `TESSDATA_VERSION` component |
| `index` | `TessdataType`, 0 to 23 (`ccutil/tessdatamanager.h`) |
| `suffix` | `kTessdataFileSuffixes[index]` |
| `offset`, `length` | byte offset and length of the component in the file, `-1` when absent |
| `present` | 1 when the component is loaded, 0 when the file does not have it |
| `sha256` | SHA-256 of the component bytes, `-` when absent |

There are always 24 data rows, whether or not the component is present: an
absent component reports `-1 / 0 / 0 / -`. The offsets and lengths come from
the header table of the file, the `present` flag and the digest come from the
loaded `TessdataManager`. The last component ends at `file_size`.

`source` is the one field that is not a function of the model file: the path
the manager was handed, absolute on the machine that wrote the dump. A
comparison across machines must ignore that line, or pass the model through
the same relative path on both. Everything else in the file is a function of
the bytes of the `.traineddata` only.

### 3.2 `unicharset.txt` — loaded unicharset

```text
tessdump 1 unicharset
builder	5.5.5
size	112
scripts	3
script	0	NULL
script	1	Common
script	2	Latin
sids	null=0	common=1	latin=2	cyrillic=0	greek=0	han=0	hiragana=0	katakana=0	thai=0	hangul=0	default=2
script_has_upper_lower	1
script_has_xheight	1
top_bottom_useful	0
has_special_codes	1
any_repeated_unicodes	0
major_right_to_left	0
columns	id	unichar	normed	normed_ids	properties	isalpha	islower	isupper	isdigit	ispunctuation	isngram	enabled	isprivate	chartype	script_id	script	other_case	mirror	direction	min_bottom	max_bottom	min_top	max_top	width	width_sd	bearing	bearing_sd	advance	advance_sd	fragment
3	C	C	3	5	1	0	1	0	0	0	1	0	A	2	Latin	87	3	0	0	255	0	255	0	0	0	0	0	0	-
```

The source is the recognizer's unicharset: `LSTMRecognizer::GetUnicharset()`,
the `UNICHARSET` that `load_from_file()` built from `TESSDATA_LSTM_UNICHARSET`
(`LSTMRecognizer::LoadCharsets`, `lstmrecognizer.cpp`). It is the object the
engine recognizes with. `Tesseract::unicharset` is a `CopyFrom()` of it and
keeps the derived fields of a fresh `UNICHARSET`; the dump uses the original.

| Field | Accessor |
|---|---|
| `size` | `size()` |
| `scripts`, `script` | `get_script_table_size()`, `get_script_from_script_id(id)` |
| `sids` | `null_sid()`, `common_sid()`, `latin_sid()`, `cyrillic_sid()`, `greek_sid()`, `han_sid()`, `hiragana_sid()`, `katakana_sid()`, `thai_sid()`, `hangul_sid()`, `default_sid()` |
| `script_has_upper_lower` | `script_has_upper_lower()` |
| `script_has_xheight` | `script_has_xheight()` |
| `top_bottom_useful` | `top_bottom_useful()` |
| `has_special_codes` | `has_special_codes()` |
| `any_repeated_unicodes` | `AnyRepeatedUnicodes()` |
| `major_right_to_left` | `major_right_to_left()` |
| `id` | the id, 0 to `size - 1` |
| `unichar` | `id_to_unichar(id)` |
| `normed` | `get_normed_unichar(id)` |
| `normed_ids` | `normed_ids(id)`, comma separated |
| `properties` | `get_properties(id)` (bit mask of the five flags) |
| `isalpha` … `ispunctuation` | `get_isalpha()`, `get_islower()`, `get_isupper()`, `get_isdigit()`, `get_ispunctuation()` |
| `isngram`, `enabled`, `isprivate` | `get_isngram()`, `get_enabled()`, `get_isprivate()` |
| `chartype` | `get_chartype(id)`: `A`, `a`, `x`, `0`, `p`; `-` when 0 |
| `script_id`, `script` | `get_script(id)` and its name |
| `other_case`, `mirror` | `get_other_case(id)`, `get_mirror(id)` |
| `direction` | `get_direction(id)`, the numeric `UNICHARSET::Direction` |
| `min_bottom` … `max_top` | `get_top_bottom(id, ...)` |
| `width` … `advance_sd` | `get_width_stats()`, `get_bearing_stats()`, `get_advance_stats()` |
| `fragment` | `get_fragment(id)->to_string()`, `-` when the id is not a fragment |

The individual flag columns are redundant with `properties` on purpose: a port
that breaks one accessor but not the bit mask still shows up.

`unicharset.txt` of a model can be compared byte for byte with
`tessdata_fast/eng` and so on, but only against a build with the same
`TESSERACT_VERSION_STR` (the `builder` line) and the same model file: the
digest of the component is in `tessdata.txt`, the unicharset itself is a
function of the model.

### 3.3 `recoder.txt` — recoder code table

```text
tessdump 1 recoder
builder	5.5.5
code_range	111
unicharset_size	112
columns	id	length	code	decoded	decoded_unichar
0	1	0	0	 
1	1	110	2	|Broken|0|1
2	1	110	2	|Broken|0|1
...
columns	prefix	is_valid_first	next_codes	final_codes
node	110	1	-	108,106,107,... 
```

The source is `LSTMRecognizer::GetRecoder()`, the `UnicharCompress` that
`LoadRecoder()` deserialized from `TESSDATA_LSTM_RECODER` (or the pass-through
encoder when the model is not recoded).

| Field | Accessor |
|---|---|
| `code_range` | `code_range()` |
| `unicharset_size` | the size of the unicharset the dump was made with |
| `id`, `length`, `code` | the id, `EncodeUnichar(id, &code)` and the code as `c0` or `c0,c1,...` |
| `decoded` | `DecodeUnichar(code)`, the id the code decodes to |
| `decoded_unichar` | `id_to_unichar(decoded)` |
| `prefix` | a proper prefix of at least one code, as the same `c0,c1,...` form |
| `is_valid_first` | `IsValidFirstCode(prefix(0))` |
| `next_codes` | `GetNextCodes(prefix)`, comma separated, `-` when empty |
| `final_codes` | `GetFinalCodes(prefix)`, comma separated, `-` when empty |

`decoded` is not always the same id as the row: `SetupDecoder()` fills the
decode map in ascending id order, so the last id that maps to a code wins. For
`eng` ids 1 and 2 both encode to `110` and both decode to `2`. The dump shows
this on purpose; it is a property of the native code, not a bug to paper over.

The `node` rows are the decoding trie: every proper prefix of every code, in
code order (shorter first, then by value). A prefix of length 1 is also a valid
start code, which is what `is_valid_first` reports.

## 4. Binarized image

The dump point is in `TessBaseAPI::Threshold()`, the single place every layout
and recognition path goes through to obtain the binary image. It is therefore
written once per processed image, whatever the page segmentation mode is.

```text
$TESS_DUMP_DIR/<input file name>.binarized.pnm
```

The file is written with Leptonica `pixWrite(..., IFF_PNM)`: a 1 bpp image
becomes a binary PBM (`P4`), 8 bpp becomes a PGM (`P5`). PNM is chosen over PNG
because it is uncompressed: the bytes are a function of the pixels only, not of
the zlib version of the build, so the dump is comparable across machines.

`tessdump binarize <tessdata-dir> <lang> <image> <out.pnm> [--psm N]` writes
the same file through `TessBaseAPI::GetThresholdedImage()`, which calls the
same `Threshold()`. The two are byte identical, which the oracle workflow
checks. With the default `thresholding_method` (Otsu) the image is already
binary; the other methods (Leptonica Otsu, Sauvola) also end in a 1 bpp image.

## 5. `tessdump`

The tool is built by `oracle/build.sh` from `oracle/tools/` and lands in
`bin/tessdump` of the oracle archive. It links the static `libtesseract.a` of
the same patched source, whole, so it sees the internal classes and calls the
dump functions, not a copy of them.

```text
Usage: tessdump <command> <tessdata-dir> <lang> [options]

  tessdata     component directory of <lang>.traineddata
  unicharset   loaded unicharset with all properties
  recoder      loaded recoder code table
  network      model spec and weight count
  model        all three, into <dir>/<model set>/<lang>/ (--out or TESS_DUMP_DIR)
  params       parameter values after loading configs, like
               `tesseract --print-parameters`
  binarize     binarized image of an image file, as a PNM

Options:
  --out <dir>       model: output directory (default: TESS_DUMP_DIR)
  --psm <n>         binarize: page segmentation mode (default: 3)
  -c <name>=<value> params, binarize: set a parameter before use
```

Examples:

```sh
ORACLE=$(tools/oracle/fetch.sh)
MODELS=artifacts/corpus/models

"$ORACLE/bin/tessdump" tessdata "$MODELS/tessdata_fast" eng
"$ORACLE/bin/tessdump" unicharset "$MODELS/tessdata_best" eng > eng-unicharset.txt
"$ORACLE/bin/tessdump" model "$MODELS/tessdata_fast" deu --out /tmp/dumps
"$ORACLE/bin/tessdump" params "$MODELS/tessdata_fast" eng "$ORACLE/share/tessdata/configs/tsv"
"$ORACLE/bin/tessdump" binarize "$MODELS/tessdata_fast" eng \
  artifacts/corpus/pages/phototest.tif /tmp/phototest.pnm
```

`params` loads the model through `TessBaseAPI::Init` with the same arguments
the CLI builds, calls `SIMDDetect::Update()` where the CLI calls it (it writes
the selected dot product method back into `dotproduct`), then prints
`Tesseract parameters:` and `TessBaseAPI::PrintVariables()`. That is byte for
byte what

```sh
tesseract --print-parameters --tessdata-dir <dir> -l eng no-image no-output
```

prints, including the parameter order and the `name<TAB>value<TAB>description`
layout, and it includes the member parameters of `Tesseract`. (`--print-parameters`
still needs the image and output-base arguments to be accepted; it prints and
returns before it uses them, so the check needs no image.) A config file is
resolved the way the CLI resolves it: `<datadir>/configs/<name>`, then
`<datadir>/tessconfigs/<name>`, then the name as given, so an absolute path
works too.

`model` writes the same three files as the dump points, through the same
`DumpModelData()`, so it uses the same escaping and the same layout.

Exit codes: `0` success, `1` the model or the file could not be read, `2` a
usage error.

## 6. What CI checks

`.github/workflows/oracle.yml` builds the oracle, unpacks the archive and then,
before packing it:

1. **`tessdump` usage** — no arguments exits 2 and prints the usage.
2. **Every model of the corpus** — `tessdump tessdata`, `unicharset` and
   `recoder` for all 12 models of `tessdata_fast` and `tessdata_best`. Each
   output must have the format line, at least 3 lines, an `lstm` component, a
   `size` line and a `code_range` line.
3. **Determinism** — a second `unicharset` run must produce identical bytes.
4. **`model` against the per-file commands** — the three files written by
   `tessdump model` into a `TESS_DUMP_DIR` tree must be byte identical to the
   output of the three individual commands.
5. **`params` against the native CLI** — `tessdump params` and
   `tesseract --print-parameters` must give byte-identical output, both without
   a config and with each of the 27 upstream configs from
   `share/tessdata/configs`. At least 5 configs must change a value, which
   fails if the config file is silently ignored by both. The 27 configs are
   `alto`, `ambigs.train`, `api_config`, `bazaar`, `bigram`, `box.train`,
   `box.train.stderr`, `digits`, `get.images`, `hocr`, `inter`, `kannada`,
   `linebox`, `logfile`, `lstm.train`, `lstmbox`, `lstmdebug`, `makebox`,
   `page`, `pdf`, `quiet`, `rebox`, `strokewidth`, `tsv`, `txt`, `unlv`,
   `wordstrbox`; `Makefile.am` of the upstream source is not installed and is
   not counted.
6. **Binarized image** — `tessdump binarize` on `pages/phototest.tif` must
   produce a PBM that is byte identical to the one the dump point writes for
   `tesseract ... -l eng --oem 1 --psm 6`, and a second engine run must write
   the same bytes again.

All of it is uploaded as the `oracle-dumps` artifact and summarised in the PR
comment, with the first lines of the three `eng` dumps.

## 7. Adding a dump point

1. Add a builder function to `src/ccutil/tessdump.cpp` — a pure function of
   `const` accessors that returns a `std::string` — and declare it in
   `tessdump.h` with `TESS_API`. Reuse `EscapeField`, `FloatField` and the
   `columns` convention; give the file a new `<kind>` and keep
   `kTessDumpFormat` or bump it if an existing file changes.
2. Add the call at the right place, guarded by `TessDumpDir() != nullptr`, and
   make sure the value it reads cannot change engine behavior.
3. Add the file to `DumpModelData()` (or a new function for a non-model dump
   such as the thresholded image) and the same command to
   `oracle/tools/tessdump.cpp`, so the tool can produce it without an image.
4. Regenerate `oracle/patches/0001-tess-dump.patch` (see below), update this
   document and the check steps in `.github/workflows/oracle.yml`.
5. Raise `ORACLE_RELEASE` in `oracle/versions.env`; the archive content
   changed. Keep `ORACLE_RELEASE_FALLBACK` on the previous release until the
   new one is published.

The patch is generated from a working copy of the pinned Tesseract:

```sh
git clone --depth 1 --branch 5.5.5 https://github.com/tesseract-ocr/tesseract.git /tmp/tess
# edit /tmp/tess, build and test
git -C /tmp/tess diff > /tmp/change.diff
# paste the change into oracle/patches/0001-tess-dump.patch, keeping its
# header comment, then check it against a pristine clone:
git -C /tmp/pristine apply --check --verbose oracle/patches/0001-tess-dump.patch
```

## 8. LSTM execution traces (M1.1)

When `TESS_DUMP_DIR` is set, each `LSTMRecognizer::RecognizeLine` call writes
`lstm/line-NNNNNN/`. Numbering is per process, in recognition-call order. Use
one process and one output directory per input image and model. The index is
`index.tsv`; tensor rows are in forward completion order (children before the
container that owns them). Paths start at `root`; each `/N` is a zero-based
child index in the enclosing Series, Parallel or Reversed. The type field is
Tesseract's numeric `NetworkType`, and the spec is `Network::spec()`.

`tessdump network <tessdata-dir> <lang>` prints the same model spec and
weight count without an image. The index also records the loaded model spec and serialized `num_weights`,
ImageData dimensions, each forward pass's prepared image, and the final
selected input and decoder output. `prepared-NNNNNN.pnm` is the Pix returned
by `PrepareLSTMInputs`, after upside-down rotation and, where applicable,
inversion. It precedes `PreparePixInput`; the `input` tensor is the actual
NetworkIO after that function. `image` rows contain pass, filename, width,
height, depth and the recognizer's coordinate scale factor. A recognition can
run more than one forward pass when testing inversion. `selected_input` and
`output` are the values actually selected for decoding. The labels and xcoords
rows are produced by `LabelsFromOutputs` on a separate decoder so dumping
cannot change the normal decoder's state. For recoded models that method uses
`LabelsViaReEncode` and its legal-code beam search; it is not a simple
per-timestep argmax.

Each tensor `.bin` is little-endian, with no native struct padding:

| Offset | Size | Meaning |
|---:|---:|---|
| 0 | 8 | ASCII `TSDIO001` |
| 8 | 4 | type: 1 signed int8, 2 IEEE 754 binary32 |
| 12 | 4 | timestep count (`NetworkIO::Width`) |
| 16 | 4 | feature count |
| 20 | 4 | stride map batch extent |
| 24 | 4 | stride map height extent |
| 28 | 4 | stride map width extent |
| 32 | remainder | timestep-major, then feature-major values; no SIMD padding |

The payload is exactly `timesteps * features` bytes for int8 or four times
that for float. Stride extents are the native map maxima and can be zero for
an uninitialized 2D stride map. The M1 reference uses single-image inputs;
the header does not encode per-image extents for heterogeneous batches.

The reference for both fast and best models is `dotproduct=generic`. Auto is
measured for diagnostics only and is not a reference. The CI report counts
lines, layer executions and differing payload bytes per model, and shows up to
ten byte differences with layer path and position. Structural differences
(including differing passes or tensor headers) are counted separately. The
first observed fast mismatch was in eng, `blocks_deslant.tif.0001.png`, at
layer `root/1/1`: payload byte 36626 was `0x4a` in auto and `0x49` in generic.
The first weighted layer uses float input even in this int8 model; an int8
model is therefore not guaranteed to have bit-identical auto and generic output.
CI records the full per-model counts on each run.

The archive contains generic traces only. All 323 lines are run with each of
eng, deu, ara and hin fast; best is capped at 16 per model, chosen round-robin
by source. Russian and Chinese models use three Latin lines as loading smoke
tests because the pinned corpus has no suitable source pages. Auto and generic
are both run for each selected pair. The diagnostic counts compare `layer`
payloads, including container outputs, in forward-pass and graph-path order;
a byte that exists only on one side counts as different. If a whole layer is
absent, it is counted as structural, not as a byte count.

For example, oracle CI at commit `24d184c` measured the following fast-model
results on its runner. A layer count is a count of layer executions with a
difference, including container layers. Values can differ on another CPU.

| Model | Lines with differences | Layer executions | Different payload bytes | Structural differences |
|---|---:|---:|---:|---:|
| eng | 68 / 323 | 250 | 1,591,602 | 0 |
| deu | 61 / 323 | 235 | 1,546,309 | 0 |
| ara | 88 / 323 | 374 | 2,714,138 | 13 |
| hin | 99 / 323 | 480 | 5,878,649 | 26 |
| rus | 0 / 3 | 0 | 0 | 0 |
| chi_sim | 0 / 3 | 0 | 0 | 0 |

That run produced 1,368 model-line pairs across fast and best, and the generic
archive was 1,121,788,515 bytes compressed. The CI comment contains the first
ten reported differences for each model and the corresponding best results.
