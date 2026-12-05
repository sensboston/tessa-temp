// Ported recognition-side checks from unittest/unicharcompress_test.cc (Tesseract 5.5.5).
// Tests requiring ComputeEncoding and training inputs are not ported; corpus recoders
// provide the serialized codebooks used by recognition.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class UnicharCompressTests
{
    private readonly ITestOutputHelper output;

    /// <summary>UnicharcompressTest constructor from unittest/unicharcompress_test.cc.</summary>
    public UnicharCompressTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    /// <summary>Corpus recoder dump and code mapping check from unittest/unicharcompress_test.cc.</summary>
    [Fact]
    public void CorpusRecoderDumpsAndMappingsMatchNative()
    {
        var corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        var reference = Environment.GetEnvironmentVariable("TESS_UNICHARSET_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_CORPUS_DIR and TESS_UNICHARSET_REFERENCE are required in CI.");
            }
            output.WriteLine("Corpus or recoder reference is not available; checks are skipped locally.");
            return;
        }

        var checkedModels = 0;
        var checkedCodes = 0;
        var checkedPrefixes = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var manager = new TessdataManager();
            var modelPath = Path.Combine(corpus, relative);
            Assert.True(manager.Init(modelPath), "Could not initialize " + relative);
            var unicharsetFile = new TFile();
            Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM_UNICHARSET, unicharsetFile), "Missing lstm-unicharset in " + relative);
            var unicharsetBytes = new byte[unicharsetFile.RemainingBytes];
            Assert.Equal(unicharsetBytes.Length, unicharsetFile.Read(unicharsetBytes));
            var unicharset = new UNICHARSET();
            Assert.True(unicharset.load_from_inmemory_file(unicharsetBytes), "Could not load lstm-unicharset in " + relative);

            var recoderFile = new TFile();
            Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM_RECODER, recoderFile), "Missing lstm-recoder in " + relative);
            var recoder = new UnicharCompress();
            Assert.True(recoder.DeSerialize(recoderFile), "Could not deserialize lstm-recoder in " + relative);

            var expectedPath = Path.Combine(reference, "recoder", setName, language + ".recoder.txt");
            Assert.True(File.Exists(expectedPath), "Missing native recoder dump: " + expectedPath);
            var expected = File.ReadAllBytes(expectedPath);
            var actual = UnicharCompressDump.Build(unicharset, recoder);
            if (!expected.AsSpan().SequenceEqual(actual.AsSpan()))
            {
                var firstDifference = 0;
                while (firstDifference < Math.Min(expected.Length, actual.Length) && expected[firstDifference] == actual[firstDifference])
                {
                    firstDifference++;
                }
                Assert.Fail(relative + ": recoder dump differs at byte " + firstDifference +
                    " (expected length " + expected.Length + ", actual length " + actual.Length + ").");
            }

            var dumpLines = Encoding.UTF8.GetString(expected).Split('\n');
            var dataEnd = Array.IndexOf(dumpLines, "columns\tprefix\tis_valid_first\tnext_codes\tfinal_codes");
            Assert.True(dataEnd > 0, relative + ": native recoder dump has no prefix table.");
            var codeCount = 0;
            for (var id = 0; id < unicharset.size(); id++)
            {
                var fields = dumpLines[5 + id].Split('\t');
                Assert.Equal(id.ToString(CultureInfo.InvariantCulture), fields[0]);
                var code = new RecodedCharID();
                var length = recoder.EncodeUnichar((uint)id, code);
                Assert.Equal(length.ToString(CultureInfo.InvariantCulture), fields[1]);
                Assert.Equal(fields[2], CodeField(code));
                Assert.Equal(fields[3], recoder.DecodeUnichar(code).ToString(CultureInfo.InvariantCulture));
                codeCount++;
            }

            checkedPrefixes += dumpLines.Skip(dataEnd + 1).Count(line => line.StartsWith("node\t", StringComparison.Ordinal));
            checkedCodes += codeCount;
            checkedModels++;
        }

        Assert.Equal(12, checkedModels);
        output.WriteLine("Checked " + checkedModels + " models, " + checkedCodes + " recoded ids and " + checkedPrefixes + " decoding prefixes.");
    }

    /// <summary>RecodedCharID value semantics from unittest/unicharcompress_test.cc.</summary>
    [Fact]
    [Trait("Category", "Kernels")]
    public void RecodedCharIdSetTruncateEqualityAndHashMatchUpstream()
    {
        var first = new RecodedCharID();
        first.Set(0, 3);
        first.Set(1, 17);
        first.Set(2, 260);

        var equal = new RecodedCharID();
        equal.Set3(3, 17, 260);
        Assert.True(first.Equals(equal));
        Assert.Equal(first.GetHashCode(), equal.GetHashCode());
        Assert.Equal((ulong)(3 ^ (17L << 7) ^ (260L << 14)), first.Hash64());

        equal.Truncate(2);
        Assert.False(first.Equals(equal));
        equal.Set(2, 260);
        Assert.True(first.Equals(equal));
        equal.Set(RecodedCharID.kMaxCodeLen, 9);
        Assert.Equal(3u, equal.length());
    }

    /// <summary>Malformed serialized recoder inputs return false without escaping exceptions.</summary>
    [Fact]
    [Trait("Category", "Kernels")]
    public void MalformedRecoderDataReturnsFalse()
    {
        var malformed = new List<byte[]>
        {
            MakeSerialized(1, new byte[] { 1, 0, 0, 0 }),
            MakeSerialized(1, MakeEntry(1, 10)),
            MakeSerialized(1, MakeEntry(1, 1, ushort.MaxValue)),
            MakeSerialized(2, MakeEntry(1, 1, 7)),
            MakeSerialized(1, MakeEntry(1, 0))
        };

        foreach (var bytes in malformed)
        {
            var file = new TFile();
            Assert.True(file.Open(bytes));
            var recoder = new UnicharCompress();
            Assert.False(recoder.DeSerialize(file));
        }
    }

    /// <summary>Corpus model list from tests/corpus.md.</summary>
    private static IEnumerable<(string Relative, string SetName, string Language)> CorpusModels()
    {
        var languages = new[] { "eng", "deu", "rus", "ara", "hin", "chi_sim" };
        foreach (var setName in new[] { "tessdata_fast", "tessdata_best" })
        {
            foreach (var language in languages)
            {
                yield return (Path.Combine("models", setName, language + ".traineddata"), setName, language);
            }
        }
    }

    /// <summary>Format a recoded code as in oracle/patches/0001-tess-dump.patch.</summary>
    private static string CodeField(RecodedCharID code)
    {
        if (code.length() == 0)
        {
            return "-";
        }

        var values = new string[code.length()];
        for (uint index = 0; index < code.length(); index++)
        {
            values[index] = code[index].ToString(CultureInfo.InvariantCulture);
        }
        return string.Join(",", values);
    }

    /// <summary>Make one RecodedCharID record from serialis.h field order.</summary>
    private static byte[] MakeEntry(sbyte normalized, uint length, params int[] values)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(unchecked((byte)normalized));
        WriteUInt32(stream, length);
        foreach (var value in values)
        {
            WriteInt32(stream, value);
        }
        return stream.ToArray();
    }

    /// <summary>Make a serialized vector of RecodedCharID entries for malformed-input tests.</summary>
    private static byte[] MakeSerialized(uint count, params byte[][] entries)
    {
        using var stream = new MemoryStream();
        WriteUInt32(stream, count);
        foreach (var entry in entries)
        {
            stream.Write(entry);
        }
        return stream.ToArray();
    }

    /// <summary>Write a serialized uint32 in the TFile little-endian test format.</summary>
    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    /// <summary>Write a serialized int32 in the TFile little-endian test format.</summary>
    private static void WriteInt32(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }
}
