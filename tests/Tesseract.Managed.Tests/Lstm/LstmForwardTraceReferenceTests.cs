// Validate the compact native trace artifact published by 180-lstm-forward-reference.sh.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Tesseract.Tests.Lstm;

public sealed class LstmForwardTraceReferenceTests
{
    // docs/DUMPS.md section 8: every tensor has a 32-byte TSDIO001 header.
    [Fact]
    public void CompactNativeTracesArePresentAndWellFormed()
    {
        string? reference = Environment.GetEnvironmentVariable("TESS_LSTM_FORWARD_REFERENCE");
        if (string.IsNullOrWhiteSpace(reference))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_LSTM_FORWARD_REFERENCE is required in CI.");
            return;
        }

        string[] indexes = Directory.GetFiles(reference, "index.tsv", SearchOption.AllDirectories);
        Assert.Equal(48, indexes.Length);
        foreach (string indexPath in indexes)
        {
            string[] rows = File.ReadAllLines(indexPath);
            Assert.Equal("tessdump\t1\tlstm", rows[0]);
            int tensors = 0;
            foreach (string row in rows)
            {
                string[] fields = row.Split('\t');
                if (fields[0] is not ("input" or "layer" or "selected_input" or "output"))
                {
                    continue;
                }
                Assert.Equal(9, fields.Length);
                string tensorPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(indexPath)!, fields[5]));
                string traceRoot = Path.GetFullPath(Path.GetDirectoryName(indexPath)!);
                Assert.True(tensorPath.StartsWith(traceRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal), tensorPath);
                byte[] bytes = File.ReadAllBytes(tensorPath);
                Assert.True(bytes.Length >= 32, tensorPath);
                Assert.Equal("TSDIO001", System.Text.Encoding.ASCII.GetString(bytes, 0, 8));
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4));
                uint width = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
                uint features = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4));
                Assert.Contains(type, new uint[] { 1, 2 });
                Assert.Equal(uint.Parse(fields[7], System.Globalization.CultureInfo.InvariantCulture), width);
                Assert.Equal(uint.Parse(fields[8], System.Globalization.CultureInfo.InvariantCulture), features);
                long elementSize = type == 1 ? 1 : 4;
                Assert.Equal(32L + width * features * elementSize, (long)bytes.Length);
                ++tensors;
            }
            Assert.True(tensors > 0, indexPath);
        }
    }
}
