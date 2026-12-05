// Structural comparison of two PDF files for the M5.3 reference (tests/native/pdf/harness.cpp writes the native PDFs
// with the real upstream renderer; PdfReferenceTests writes the managed PDFs and compares them with this class).
//
// The files are not compared byte for byte: the compressed bytes depend on the zlib implementation. A file is parsed
// through its xref table. Every in-use object is read at the offset of the xref table, its dictionary is taken up to
// the stream keyword (or endobj), and the stream data is read with the /Length of the dictionary.
//
// Compared, for every object number:
// - the same object numbers in both files;
// - the same dictionary text, with the /CreationDate and /ModDate values left out and, for encoded streams (any
//   /Filter), the /Length value left out (the encoded length can differ between implementations);
// - the same stream data: FlateDecode streams are inflated and compared byte for byte; CCITTFaxDecode (group 4)
//   streams are decoded to their pixels (width, height and one byte per pixel) and the pixels are compared; the other
//   streams (DCTDecode, JPXDecode) are compared as they are stored. The encoded bytes of a G4 stream may differ
//   between encoders while the pixels are the same; docs/PDF.md lists the known differences.
// Checked for each file on its own: the xref table has the size of the trailer, every 10-digit offset points at the
// header "N 0 obj" of its object, startxref points at the xref keyword, and every stream has an endstream and endobj
// behind its data.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Leptonica;

namespace Tesseract.Tests.Api;

// One object of a parsed PDF.
internal sealed class PdfObjectInfo
{
    // The dictionary text, normalized as described in the header of the file.
    internal string Dict = string.Empty;

    // True when the object has a stream.
    internal bool HasStream;

    // The stream data, inflated for FlateDecode. Empty for an object without a stream.
    internal byte[] Data = Array.Empty<byte>();
}

// A PDF file parsed through its xref table.
internal sealed class PdfStructure
{
    private static readonly Regex XrefEntryRegex = new Regex(@"\G(\d{10}) (\d{5}) ([nf]) \n", RegexOptions.CultureInvariant);
    private static readonly Regex ObjectHeaderRegex = new Regex(@"\G(\d+) (\d+) obj\n", RegexOptions.CultureInvariant);
    private static readonly Regex StreamStartRegex = new Regex(@"\G([\s\S]*?)>>\s*stream\r?\n", RegexOptions.CultureInvariant);
    private static readonly Regex PlainEndRegex = new Regex(@"\G([\s\S]*?)endobj", RegexOptions.CultureInvariant);
    private static readonly Regex EndStreamRegex = new Regex(@"\Gendstream\s*endobj", RegexOptions.CultureInvariant);
    private static readonly Regex LengthRegex = new Regex(@"/Length\s+(\d+)", RegexOptions.CultureInvariant);
    private static readonly Regex LengthValueRegex = new Regex(@"/Length\s+\d+", RegexOptions.CultureInvariant);
    private static readonly Regex DateRegex = new Regex(@"/(CreationDate|ModDate)\s*\((?:[^()\\]|\\.)*\)", RegexOptions.CultureInvariant);
    private static readonly Regex SpacesRegex = new Regex(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex StartXrefRegex = new Regex(@"^startxref\s+(\d+)\s+%%EOF", RegexOptions.CultureInvariant);
    private static readonly Regex XrefHeaderRegex = new Regex(@"^xref\n0 (\d+)\n", RegexOptions.CultureInvariant);
    private static readonly Regex TrailerSizeRegex = new Regex(@"^trailer\s*<<\s*/Size (\d+)", RegexOptions.CultureInvariant);

    // The objects by number (only the objects that the xref table lists as in use and that parsed).
    internal readonly SortedDictionary<int, PdfObjectInfo> Objects = new SortedDictionary<int, PdfObjectInfo>();

    // Structural problems of this file (for example a broken xref offset).
    internal readonly List<string> Problems = new List<string>();

    // Parses the bytes of a PDF file. The problems are kept in the result; the parse goes on as far as it can.
    internal static PdfStructure Parse(byte[] bytes)
    {
        var doc = new PdfStructure();
        // Latin-1 maps every byte to one character, so the offsets of the text are the offsets of the bytes.
        string text = Encoding.Latin1.GetString(bytes);
        int startxref = text.LastIndexOf("startxref", StringComparison.Ordinal);
        if (startxref < 0)
        {
            doc.Problems.Add("no startxref");
            return doc;
        }
        Match sx = StartXrefRegex.Match(text.Substring(startxref));
        if (!sx.Success)
        {
            doc.Problems.Add("startxref is not followed by an offset and %%EOF");
            return doc;
        }
        int xrefOffset = int.Parse(sx.Groups[1].Value, CultureInfo.InvariantCulture);
        if (!StartsAt(text, xrefOffset, "xref"))
        {
            doc.Problems.Add("startxref " + xrefOffset + " does not point at xref");
            return doc;
        }
        Match header = XrefHeaderRegex.Match(text.Substring(xrefOffset));
        if (!header.Success)
        {
            doc.Problems.Add("bad xref header");
            return doc;
        }
        int size = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
        int pos = xrefOffset + header.Length;
        var offsets = new long[size];
        var inUse = new bool[size];
        for (int i = 0; i < size; ++i)
        {
            Match entry = XrefEntryRegex.Match(text, pos);
            if (!entry.Success)
            {
                doc.Problems.Add("bad xref entry " + i);
                return doc;
            }
            offsets[i] = long.Parse(entry.Groups[1].Value, CultureInfo.InvariantCulture);
            inUse[i] = entry.Groups[3].Value == "n";
            pos += entry.Length;
        }
        Match trailer = TrailerSizeRegex.Match(text.Substring(pos));
        if (!trailer.Success || int.Parse(trailer.Groups[1].Value, CultureInfo.InvariantCulture) != size)
        {
            doc.Problems.Add("the trailer /Size is not the size of the xref table");
        }
        for (int i = 1; i < size; ++i)
        {
            if (!inUse[i])
            {
                continue;
            }
            doc.ParseObject(bytes, text, i, offsets[i]);
        }
        return doc;
    }

    // Compares two PDF files given as bytes: the same objects, the same dictionaries and the same stream data. Returns
    // the differences (an empty list when the files match structurally).
    internal static List<string> Compare(byte[] native, byte[] managed)
    {
        PdfStructure a = Parse(native);
        PdfStructure b = Parse(managed);
        var problems = new List<string>();
        problems.AddRange(a.Problems.Select(p => "native: " + p));
        problems.AddRange(b.Problems.Select(p => "managed: " + p));
        foreach (int number in a.Objects.Keys.Except(b.Objects.Keys))
        {
            problems.Add("object " + number + " is in the native file only");
        }
        foreach (int number in b.Objects.Keys.Except(a.Objects.Keys))
        {
            problems.Add("object " + number + " is in the managed file only");
        }
        foreach (int number in a.Objects.Keys)
        {
            if (!b.Objects.TryGetValue(number, out PdfObjectInfo? other))
            {
                continue;
            }
            PdfObjectInfo nativeObject = a.Objects[number];
            if (nativeObject.Dict != other!.Dict)
            {
                problems.Add("object " + number + " dictionary differs: native [" + nativeObject.Dict + "], managed [" +
                             other.Dict + "]");
            }
            if (nativeObject.HasStream != other.HasStream)
            {
                problems.Add("object " + number + " has a stream in one file only");
            }
            if (!nativeObject.Data.AsSpan().SequenceEqual(other.Data))
            {
                problems.Add("object " + number + " stream data differs: " + DescribeDifference(nativeObject.Data, other.Data));
            }
        }
        return problems;
    }

    // Reads the object of the given number at the given offset of the xref table.
    private void ParseObject(byte[] bytes, string text, int number, long offset)
    {
        if (offset < 0 || offset >= text.Length)
        {
            Problems.Add("object " + number + " has an offset outside the file");
            return;
        }
        Match header = ObjectHeaderRegex.Match(text, (int)offset);
        if (!header.Success || header.Groups[1].Value != number.ToString(CultureInfo.InvariantCulture))
        {
            Problems.Add("the xref offset of object " + number + " does not point at its header");
            return;
        }
        int bodyStart = (int)offset + header.Length;
        Match stream = StreamStartRegex.Match(text, bodyStart);
        var info = new PdfObjectInfo();
        if (stream.Success && !stream.Groups[1].Value.Contains("endobj", StringComparison.Ordinal))
        {
            string dict = stream.Groups[1].Value + ">>";
            Match length = LengthRegex.Match(dict);
            if (!length.Success)
            {
                Problems.Add("object " + number + " stream has no /Length");
                return;
            }
            int streamLength = int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture);
            int dataStart = bodyStart + stream.Length;
            if (dataStart + streamLength > bytes.Length)
            {
                Problems.Add("object " + number + " stream runs past the end of the file");
                return;
            }
            var data = new byte[streamLength];
            Buffer.BlockCopy(bytes, dataStart, data, 0, streamLength);
            bool flate = dict.Contains("/FlateDecode", StringComparison.Ordinal);
            bool g4 = dict.Contains("/CCITTFaxDecode", StringComparison.Ordinal);
            if (flate)
            {
                try
                {
                    data = Inflate(data);
                }
                catch (InvalidDataException)
                {
                    Problems.Add("object " + number + " FlateDecode data does not inflate");
                    return;
                }
            }
            else if (g4)
            {
                try
                {
                    data = DecodeG4Pixels(dict, data);
                }
                catch (Exception e) when (e is InvalidDataException || e is LeptonicaException)
                {
                    Problems.Add("object " + number + " CCITTFaxDecode data does not decode: " + e.Message);
                    return;
                }
            }
            if (!EndStreamRegex.Match(text, dataStart + streamLength).Success)
            {
                Problems.Add("object " + number + " has no endstream and endobj after its data");
            }
            info.HasStream = true;
            info.Data = data;
            info.Dict = Normalize(dict, dict.Contains("/Filter", StringComparison.Ordinal));
        }
        else
        {
            Match plain = PlainEndRegex.Match(text, bodyStart);
            if (!plain.Success)
            {
                Problems.Add("object " + number + " has no endobj");
                return;
            }
            info.Dict = Normalize(plain.Groups[1].Value, false);
        }
        Objects[number] = info;
    }

    // The dictionary text without the dates, with the /Length of the compressed streams left out and the white space
    // collapsed to one space.
    private static string Normalize(string dict, bool compressed)
    {
        string text = DateRegex.Replace(dict, string.Empty);
        if (compressed)
        {
            text = LengthValueRegex.Replace(text, "/Length *");
        }
        return SpacesRegex.Replace(text, " ").Trim();
    }

    // The pixels of a CCITTFaxDecode (group 4) stream: the width and the height as four big-endian bytes each, then one
    // byte per pixel (0 or 1). The stream is wrapped in a one-strip TIFF and read by Leptonica.Managed. The dictionary
    // gives the columns (/Columns) and the rows (/Height); the decode parameter K must be -1 (group 4).
    private static byte[] DecodeG4Pixels(string dict, byte[] data)
    {
        Match k = Regex.Match(dict, @"/K\s+(-?\d+)");
        Match columns = Regex.Match(dict, @"/Columns\s+(\d+)");
        Match height = Regex.Match(dict, @"/Height\s+(\d+)");
        if (!k.Success || k.Groups[1].Value != "-1")
        {
            throw new InvalidDataException("only group 4 (K -1) is decoded");
        }
        if (!columns.Success || !height.Success)
        {
            throw new InvalidDataException("the dictionary has no /Columns or /Height");
        }
        int width = int.Parse(columns.Groups[1].Value, CultureInfo.InvariantCulture);
        int rows = int.Parse(height.Groups[1].Value, CultureInfo.InvariantCulture);
        Pix? pix = Pix.ReadMem(WrapG4AsTiff(data, width, rows));
        if (pix == null || pix.Width != width || pix.Height != rows || pix.Depth != 1)
        {
            throw new InvalidDataException("the decoded pixels do not match the dictionary");
        }
        var pixels = new byte[8 + width * rows];
        Array.Copy(BigEndian(width), 0, pixels, 0, 4);
        Array.Copy(BigEndian(rows), 0, pixels, 4, 4);
        for (int y = 0; y < rows; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                pix.GetPixel(x, y, out uint value);
                pixels[8 + y * width + x] = (byte)(value != 0 ? 1 : 0);
            }
        }
        return pixels;
    }

    // A single-strip little-endian TIFF with the G4 data as its strip (TIFF 6.0: Compression 4, BlackIsZero).
    private static byte[] WrapG4AsTiff(byte[] data, int width, int rows)
    {
        const ushort entryCount = 8;
        const uint ifdOffset = 8;
        uint dataOffset = ifdOffset + 2 + (uint)entryCount * 12 + 4;
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms))
        {
            w.Write((byte)'I');
            w.Write((byte)'I');
            w.Write((ushort)42);
            w.Write(ifdOffset);
            w.Write(entryCount);
            WriteEntry(w, 256, 3, (uint)width);        // ImageWidth, SHORT
            WriteEntry(w, 257, 3, (uint)rows);         // ImageLength, SHORT
            WriteEntry(w, 258, 3, 1);                  // BitsPerSample, SHORT
            WriteEntry(w, 259, 3, 4);                  // Compression, SHORT: CCITT group 4
            WriteEntry(w, 262, 3, 1);                  // PhotometricInterpretation, SHORT: BlackIsZero
            WriteEntry(w, 273, 4, dataOffset);         // StripOffsets, LONG
            WriteEntry(w, 278, 4, (uint)rows);         // RowsPerStrip, LONG
            WriteEntry(w, 279, 4, (uint)data.Length);  // StripByteCounts, LONG
            w.Write(0u);                               // no next IFD
            w.Write(data);
        }
        return ms.ToArray();
    }

    // One IFD entry with one value: SHORT values fill the first two bytes of the value field.
    private static void WriteEntry(BinaryWriter w, ushort tag, ushort type, uint value)
    {
        w.Write(tag);
        w.Write(type);
        w.Write(1u);
        if (type == 3)
        {
            w.Write((ushort)value);
            w.Write((ushort)0);
        }
        else
        {
            w.Write(value);
        }
    }

    // The four bytes of an unsigned value, most significant first.
    private static byte[] BigEndian(int value)
    {
        return new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
    }

    // The zlib data inflated to the original bytes (the FlateDecode filter).
    private static byte[] Inflate(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    // True when the token is at the offset of the text.
    private static bool StartsAt(string text, int offset, string token)
    {
        return offset >= 0 && offset + token.Length <= text.Length &&
               string.CompareOrdinal(text, offset, token, 0, token.Length) == 0;
    }

    // The lengths, the first byte that differs in the common part and the last bytes of both (for the test output).
    private static string DescribeDifference(byte[] native, byte[] managed)
    {
        int common = Math.Min(native.Length, managed.Length);
        int first = -1;
        for (int i = 0; i < common; ++i)
        {
            if (native[i] != managed[i])
            {
                first = i;
                break;
            }
        }
        if (first < 0 && native.Length == managed.Length)
        {
            return "no difference";
        }
        string where = first < 0
                           ? "the common part is equal"
                           : "first difference at byte " + first + " (" + native[first] + " native, " + managed[first] + " managed)";
        return "length " + native.Length + " native, " + managed.Length + " managed; " + where +
               "; native ends " + Tail(native) + ", managed ends " + Tail(managed);
    }

    // The last four bytes in hex.
    private static string Tail(byte[] data)
    {
        int start = Math.Max(0, data.Length - 4);
        return BitConverter.ToString(data, start, data.Length - start);
    }
}
