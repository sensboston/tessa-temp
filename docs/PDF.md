# PDF renderer (M5.3): reference and known differences

`src/Tesseract.Managed/Api/PdfRenderer.cs` is the port of upstream `api/pdfrenderer.cpp` (TessPDFRenderer, Tesseract
5.5.5). The reference is `tests/native/pdf/harness.cpp`, built with the real upstream sources by
`tools/reference/360-pdf-reference.sh`. The test `tests/Tesseract.Managed.Tests/Api/PdfReferenceTests.cs` compares the
managed PDF with the native PDF of every case through `PdfStructure.cs`.

## What is compared

The PDF bytes are not compared. A file is parsed through its xref table and compared object by object:

- the same object numbers;
- the same dictionaries, without `/CreationDate` and `/ModDate`, and without the `/Length` of encoded streams (any stream with a `/Filter`);
- the same stream data:
  - `FlateDecode`: inflated and compared byte for byte;
  - `CCITTFaxDecode` (group 4): decoded to pixels and the pixels are compared bit for bit (see below);
  - other filters (`DCTDecode`, `JPXDecode`): compared as stored.

The xref table is checked on both sides: the offsets point at the object headers, the size matches the trailer, and
`startxref` points at `xref`.

## Known differences

### G4 (CCITTFaxDecode) streams: trailing byte

Upstream builds the G4 data of a 1-bit image with libtiff: it writes a temporary TIFF with `pixWrite(IFF_TIFF_G4)` and
extracts the strip. The libtiff strip ends with one extra `0x00` byte. The managed G4 data (Leptonica.Managed) does not
have that byte. The decoded pixels are the same.

Because of this, the encoded bytes of G4 streams are not equal, and the test compares the decoded pixels instead
(the rule is the same as for FlateDecode: the compressed form may differ, the content must be equal).

Fixing the trailing byte is a task for Leptonica.Managed, in a separate release. When that release is in use, the
decoded comparison still applies and the PDF bytes of 1-bit images become equal.

### Compressed bytes of FlateDecode streams

The managed streams use `ZLibStream` (`CompressionLevel.Optimal`), upstream uses zlib level 6. The compressed bytes can
differ; the inflated data is compared.

### Not written by the port

- The debug output of upstream (`DEBUG_PDF`, `NO_PDF_COMPRESSION`) is not ported. Release builds (NDEBUG) compress the
  streams, and the reference is built with NDEBUG.
- The font is always the built-in `GlyphLessFont` of `pdf_ttf.h` in the reference (the data directory is empty). A
  `pdf.ttf` in the data directory is read as upstream does, but no test covers it.

## Layout

The reference cases use PSM 13 (raw line). The real `SegmentPage` is not ported yet (BaselineDetect M3.10 and
make_single_word M3.13 throw NotImplementedException). The main test therefore uses the stand-in layout
(`LineLayoutStandIn`, test only) with the rows of the baseapi reference. The real-layout test is `RealPageLayoutFact`:
it is skipped with a message until those stages land.

## Images that the renderer rejects

Leptonica can fail to encode an image (for example `max asperity > 50` for one case). Upstream `AddImage` then returns
false and the document is still written. The reference keeps that PDF and records `fail`; the managed run must return
false for the same case.
