# OCR corpus

The corpus is downloaded on demand to `artifacts/corpus`. That directory is already
ignored by Git. The manifest contains a pinned raw URL, SHA-256, byte size, license and set
for every file. `tools/corpus/fetch.sh` verifies the digest and size before keeping a file.
A second run keeps files that already match both checks.

Pinned revisions are in `corpus/versions.env`:

| Repository | Commit |
|---|---|
| `tesseract-ocr/tessdata_fast` | `87416418657359cb625c412a48b6e1d6d41c29bd` |
| `tesseract-ocr/tessdata_best` | `e12c65a915945e4c28e237a9b52bc4a8f39a0cec` |
| `tesseract-ocr/test` | `232ff181c66516116ec0e84c4963f70de15050fd` |

The `test` revision is the submodule revision used by Tesseract 5.5.5.

## Sets

| Set | Files | Contents |
|---|---:|---|
| `models` | 12 | Fast and best models for English, German, Russian, Arabic, Hindi and Simplified Chinese. |
| `blocks` | 8 | Small or single-block samples, including Latin, Arabic RTL, Devanagari, slanted text and synthetic font samples. |
| `pages` | 7 | Single-column printed pages, varied Latin text, a multi-column page with a picture, rotated text and scanned pages. |
| `lines` | 323 | Generated grayscale textline crops from pages and blocks; see `corpus/lines.tsv`. |

### Models

The model files are stored under `models/tessdata_fast` and `models/tessdata_best`.
The `tessdata_fast` and `tessdata_best` READMEs state that all data in each repository
are Apache-2.0 licensed. Each model row records `Apache-2.0` in the manifest.

| Repository | Language files |
|---|---|
| `tessdata_fast` | `eng.traineddata`, `deu.traineddata`, `rus.traineddata`, `ara.traineddata`, `hin.traineddata`, `chi_sim.traineddata` |
| `tessdata_best` | `eng.traineddata`, `deu.traineddata`, `rus.traineddata`, `ara.traineddata`, `hin.traineddata`, `chi_sim.traineddata` |

Exact file sizes and checksums are in `corpus/manifest.tsv`.

### Blocks

All selected images are from `testing/` in the pinned `tesseract-ocr/test` repository.
The repository-level `LICENSE` is Apache-2.0. The `testing/README.md` has no different
license for these files, so every selected image row records `Apache-2.0`.

| File | Coverage |
|---|---|
| `HelloGoogle.tif` | Large synthetic Latin text. |
| `arabic.tif` | Arabic RTL sample. |
| `devatest.png` | Multi-line Devanagari sample. |
| `raaj.tif` | Devanagari word sample. |
| `viet.tif` | Vietnamese Latin text with diacritics. |
| `deslant.tif` | Slanted text sample. |
| `trainingtimes.tif` | Synthetic Times-style font sample. |
| `trainingital.tif` | Synthetic italic font sample. |

### Pages

Every page row records `Apache-2.0` from the test repository-level `LICENSE`; there is no
file-specific license in `testing/README.md` for these images.

| File | Coverage |
|---|---|
| `phototest.tif` | Synthetic, one-column English page; used for the native OCR smoke check. |
| `phototest_2.tif` | Reflowed English page with larger printed text. |
| `eurotext.tif` | One-column Latin text with several European languages and accents. |
| `segmodeimg.tif` | Complex layout with multiple text columns and a picture. |
| `phototestrot.tif` | Rotated version of a synthetic English page. |
| `8071_093.3B.tif` | Binarized scan page. |
| `8087_054.3G.tif` | Grayscale scanned page with small printed text. |

The pinned repository has no table, Cyrillic or Chinese page image. The available Arabic
and Devanagari examples are blocks, not full pages. Those gaps are recorded rather than
filled with files of unclear origin or license. The external-source Hebrew images and
external fonts described in `testing/README.md` are not included.

## Fetch and update

```sh
export TESS_CORPUS_DIR="$(tools/corpus/fetch.sh)"
dotnet test tests/Tesseract.Managed.Tests -c Release
```

The script can also print a custom destination with `CORPUS_DEST=...`; set
`CORPUS_MANIFEST=...` to check another manifest. It downloads canonical raw URLs pinned to
the commits above, checks SHA-256 and size, and reports a bad file by name. If the raw host
is unavailable, it uses GitHub's raw contents API for the same pinned file.

To update the corpus:

1. Check the upstream README and LICENSE files, including the `testing/README.md` and any
   subdirectory license notes. Do not add an image whose license or origin is unclear.
2. Resolve and review the intended upstream commits. Update `corpus/versions.env` and every
   affected raw URL in `corpus/manifest.tsv` together. Keep the `test` pin aligned with the
   Tesseract submodule revision.
3. Download each selected file from its pinned raw URL and update its exact byte size and
   SHA-256 in the manifest. The fetch script validates the values before accepting files.
4. Run `tools/corpus/fetch.sh` twice. The first run downloads or repairs files; the second
   run verifies the cached files without downloading them again.

The CI cache key includes `corpus/manifest.tsv` and `corpus/versions.env`. Corpus assets are
not committed to the repository.
## Line crop generator

`tools/corpus/make_lines.py` extracts level 4 (textline) boxes from the native
oracle CLI TSV output. It uses PSM 3 for pages and PSM 6 for blocks, and the
fast model for the source language: Arabic and Devanagari blocks use `ara` and
`hin`, `eurotext` uses `deu`, and the other sources use `eng`. It sorts boxes
by top, left, width and height, clips a five-pixel margin to the original image,
and saves 8-bit grayscale PNGs. The output TSV records source, language, PSM,
clipped rectangle and SHA-256 for each crop. Extra PNGs in the output directory
are rejected, so use an empty directory. The manifest must be generated with
Pillow 11.3.0 and the same oracle and PNG compression libraries; PNG bytes are
not guaranteed identical across different encoder versions.

```sh
python3 -m pip install Pillow==11.3.0
python3 tools/corpus/make_lines.py --corpus artifacts/corpus \
  --tesseract artifacts/oracle/bin/tesseract --output artifacts/lines \
  --manifest artifacts/lines.tsv
python3 -m unittest discover -s tests/corpus-tools -v
```

The rotated page `phototestrot.tif` is excluded: PSM 3 returns vertical crops
that are not horizontal raw text lines for PSM 13. It remains in `pages` for
later layout work.

The pinned list contains 297 English, 12 German, 1 Arabic and 13 Hindi source
lines. The full list and crop hashes are in `corpus/lines.tsv`. Oracle CI
regenerates the set twice, checks both manifests against each other and against
the committed file, and uploads the crops without committing image files.
