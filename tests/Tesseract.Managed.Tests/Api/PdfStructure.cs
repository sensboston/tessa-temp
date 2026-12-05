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
// - the same stream data: FlateDecode streams are inflated and compared byte for byte, the other streams (DCTDecode,
//   CCITTFaxDecode, JPXDecode) are compared as they are stored.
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
