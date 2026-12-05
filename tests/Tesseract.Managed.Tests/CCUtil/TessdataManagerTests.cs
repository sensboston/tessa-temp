using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class TessdataManagerTests
{
    /// <summary>Directory and GetComponent parity from docs/MILESTONES.md M0.8.</summary>
    [Fact]
    public void CorpusDirectoryAndComponentsMatchNativeReference()
    {
        var corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        var reference = Environment.GetEnvironmentVariable("TESS_TESSDATA_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_CORPUS_DIR and TESS_TESSDATA_REFERENCE are required in CI.");
            }

            return;
        }

        var hashesPath = Path.Combine(reference, "components.sha256.tsv");
        Assert.True(File.Exists(hashesPath), $"Native component hashes not found: {hashesPath}");
        var expectedHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(hashesPath))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var fields = line.Split('\t');
            Assert.Equal(3, fields.Length);
            expectedHashes.Add(fields[0] + "\t" + fields[1], fields[2]);
        }

        var checkedModels = 0;
        var checkedComponents = 0;
        foreach (var model in CorpusModelPaths())
        {
            var relative = model.Replace('\\', '/');
            var modelPath = Path.Combine(corpus, model);
            Assert.True(File.Exists(modelPath), $"Missing corpus model: {relative}");
            var manager = new TessdataManager();
            Assert.True(manager.Init(modelPath), $"Could not initialize {relative}");

            var directoryPath = Path.Combine(reference, "directories", relative + ".directory");
            Assert.True(File.Exists(directoryPath), $"Native directory reference not found: {relative}");
            Assert.Equal(File.ReadAllText(directoryPath), manager.Directory());

            foreach (TessdataType type in Enum.GetValues<TessdataType>())
            {
                if (type == TessdataType.TESSDATA_NUM_ENTRIES || !manager.IsComponentAvailable(type))
                {
                    continue;
                }

                var suffix = TessdataManager.SuffixForType(type);
                Assert.True(expectedHashes.TryGetValue(relative + "\t" + suffix, out var expectedHash),
                    $"Missing native hash for {relative}:{suffix}");
                var componentFile = new TFile();
                Assert.True(manager.GetComponent(type, componentFile), $"Could not read {relative}:{suffix}");
                var component = new byte[componentFile.RemainingBytes];
                Assert.Equal(component.Length, componentFile.Read(component));
                var actualHash = Convert.ToHexString(SHA256.HashData(component)).ToLowerInvariant();
                Assert.Equal(expectedHash!, actualHash);
                checkedComponents++;
            }

            checkedModels++;
        }

        Assert.Equal(12, checkedModels);
        Assert.True(checkedComponents > 12);
    }

    /// <summary>TessdataTypeFromFileSuffix and IsBaseAvailable from ccutil/tessdatamanager.cpp.</summary>
    [Fact]
    public void DetectsComponentNamesAndAvailabilityLikeUpstream()
    {
        Assert.True(TessdataManager.TessdataTypeFromFileSuffix("lstm-word-dawg", out var type));
        Assert.Equal(TessdataType.TESSDATA_LSTM_SYSTEM_DAWG, type);
        Assert.True(TessdataManager.TessdataTypeFromFileName("/tmp/eng.lstm", out type));
        Assert.Equal(TessdataType.TESSDATA_LSTM, type);
        Assert.False(TessdataManager.TessdataTypeFromFileName("eng.", out _));
        Assert.False(TessdataManager.TessdataTypeFromFileSuffix("unknown", out _));

        var manager = new TessdataManager();
        Assert.False(manager.IsBaseAvailable());
        Assert.False(manager.IsLSTMAvailable());
        Assert.False(manager.IsComponentAvailable(TessdataType.TESSDATA_LSTM));
    }

    /// <summary>Corrupt traineddata handling from ccutil/tessdatamanager.cpp.</summary>
    [Fact]
    public void MalformedComponentCountsAndTruncatedModelsReturnFalseOrStayBounded()
    {
        var invalidCount = new byte[] { 0xe9, 0x03, 0, 0 };
        var manager = new TessdataManager();
        Assert.False(manager.LoadMemBuffer("bad-count", invalidCount));
        var truncatedOffsetTable = new byte[] { 24, 0, 0, 0 };
        Assert.False(manager.LoadMemBuffer("short-offsets", truncatedOffsetTable));

        var corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(corpus))
        {
            return;
        }

        const int stride = 4 * 1024 * 1024;
        foreach (var relative in CorpusModelPaths())
        {
            var bytes = File.ReadAllBytes(Path.Combine(corpus, relative));
            for (var length = stride; length < bytes.Length; length += stride)
            {
                var truncated = new TessdataManager();
                var copy = bytes.AsSpan(0, length).ToArray();
                _ = truncated.LoadMemBuffer("truncated", copy);
            }
        }
    }

    /// <summary>Model filenames from tests/corpus.md.</summary>
    private static IEnumerable<string> CorpusModelPaths()
    {
        var languages = new[] { "eng", "deu", "rus", "ara", "hin", "chi_sim" };
        foreach (var repository in new[] { "tessdata_fast", "tessdata_best" })
        {
            foreach (var language in languages)
            {
                yield return Path.Combine("models", repository, language + ".traineddata");
            }
        }
    }
}
