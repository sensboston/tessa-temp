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
| `lines` | 0 | Not part of M0.4. M1.1 will create line crops from pages using native reference output. |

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