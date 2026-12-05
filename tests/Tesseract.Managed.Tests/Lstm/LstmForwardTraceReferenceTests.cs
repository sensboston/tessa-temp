// Validate the compact native trace artifact published by 180-lstm-forward-reference.sh.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Formats.Tar;
using System.Text;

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

        string archivePath = Path.Combine(reference, "lstm-forward-traces.tar.gz");
        Assert.True(File.Exists(archivePath), "Missing " + archivePath);
        HashSet<string> files = new HashSet<string>(StringComparer.Ordinal);
        List<(string Path, string Text)> indexes = new List<(string Path, string Text)>();
        using FileStream archive = File.OpenRead(archivePath);
        using GZipStream gzip = new GZipStream(archive, CompressionMode.Decompress);
        using TarReader reader = new TarReader(gzip);
        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) != null)
        {
            string path = entry.Name.Replace('\\', '/');
            if (entry.EntryType != TarEntryType.RegularFile)
            {
                continue;
            }
            files.Add(path);
            if (path.EndsWith("/index.tsv", StringComparison.Ordinal))
            {
                using MemoryStream content = new MemoryStream();
                entry.DataStream!.CopyTo(content);
                indexes.Add((path, Encoding.UTF8.GetString(content.ToArray())));
            }
            else if (path.EndsWith(".bin", StringComparison.Ordinal))
            {
                Stream data = entry.DataStream!;
                byte[] header = new byte[32];
                int read = 0;
                while (read < header.Length)
                {
                    int count = data.Read(header, read, header.Length - read);
                    Assert.True(count > 0, "Truncated tensor header: " + path);
                    read += count;
                }
                Assert.Equal("TSDIO001", Encoding.ASCII.GetString(header, 0, 8));
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
                uint width = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12, 4));
                uint features = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16, 4));
                Assert.Contains(type, new uint[] { 1, 2 });
                long itemSize = type == 1 ? 1 : 4;
                Assert.Equal(32L + width * features * itemSize, entry.Length);
            }
        }

        Assert.Equal(48, indexes.Count);
        foreach ((string path, string text) in indexes)
        {
            string[] rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal("tessdump\t1\tlstm", rows[0]);
            int tensorCount = 0;
            string directory = path[..path.LastIndexOf('/')];
            foreach (string row in rows)
            {
                string[] fields = row.Split('\t');
                if (fields[0] is not ("input" or "layer" or "selected_input" or "output"))
                {
                    continue;
                }
                Assert.Equal(9, fields.Length);
                Assert.True(files.Contains(directory + "/" + fields[5]), "Missing tensor file: " + fields[5]);
                uint timesteps = uint.Parse(fields[7], CultureInfo.InvariantCulture);
                uint features = uint.Parse(fields[8], CultureInfo.InvariantCulture);
                Assert.True(timesteps > 0 && features > 0);
                ++tensorCount;
            }
            Assert.True(tensorCount > 0, path);
        }
    }
}
