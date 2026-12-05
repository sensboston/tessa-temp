// Corpus checks for the UNICHARSET port (docs/MILESTONES.md M0.10):
// the managed unicharset.txt dump of every corpus model must match the
// native tessdump output byte for byte, and encode_string must match the
// native harness (tests/native/unicharset/harness.cpp) on multi-script
// and unknown-symbol probes. Both references are built by the reference
// CI job from the oracle tessdump and an upstream 5.5.5 harness.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class UnicharsetDumpTests
{
    private readonly ITestOutputHelper output;

    public UnicharsetDumpTests(ITestOutputHelper output) => this.output = output;

    // Probe strings for encode_string, as UTF-8 bytes: Latin, Cyrillic,
    // Arabic, Devanagari, Han, unknown symbols, cleanup cases and broken
    // UTF-8. The native harness uses the same list.
    private static readonly byte[][] EncodeProbes =
    {
        Encoding.UTF8.GetBytes("affine"),
        Encoding.UTF8.GetBytes("Hello, World! 123"),
        new byte[] { 0xD0, 0x9F, 0xD1, 0x80, 0xD0, 0xB8, 0xD0, 0xB2, 0xD0, 0xB5, 0xD1, 0x82 },
        new byte[] { 0xD9, 0x85, 0xD8, 0xB1, 0xD8, 0xAD, 0xD8, 0xA8, 0xD8, 0xA7 },
        new byte[] { 0xE0, 0xA4, 0xA8, 0xE0, 0xA4, 0xAE, 0xE0, 0xA4, 0xB8, 0xE0, 0xA5, 0x8D, 0xE0, 0xA4, 0xA4, 0xE0, 0xA5, 0x87 },
        new byte[] { 0xE4, 0xBD, 0xA0, 0xE5, 0xA5, 0xBD, 0xE4, 0xB8, 0x96, 0xE7, 0x95, 0x8C },
        new byte[] { (byte)'a', 0xF0, 0x9F, 0x98, 0x80, (byte)'b' },
        new byte[] { (byte)'a', 0xD9, 0x80, (byte)'b' },
        new byte[] { (byte)'a', 0xEF, 0xAC, 0x81, (byte)'n', (byte)'e' },
        new byte[] { 0xE2, 0x82, 0xAC, (byte)'5' },
        new byte[] { (byte)'a', 0xD0, 0x9F, (byte)'b' },
        Array.Empty<byte>(),
        new byte[] { (byte)'a', 0x80, (byte)'b' },
        Encoding.UTF8.GetBytes(" "),
        new byte[] { 0xEF, 0xAC, 0x82, (byte)'a', (byte)'g' }
    };

    /// <summary>Property dump exact for every corpus model, from MILESTONES.md M0.10.</summary>
    [Fact]
    public void CorpusUnicharsetDumpsMatchNative()
    {
        var corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        var reference = Environment.GetEnvironmentVariable("TESS_UNICHARSET_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_CORPUS_DIR and TESS_UNICHARSET_REFERENCE are required in CI.");
            }
            output.WriteLine("Corpus or unicharset reference is not available; checks are skipped locally.");
            return;
        }

        var checkedModels = 0;
        var checkedIds = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var modelPath = Path.Combine(corpus, relative);
            Assert.True(File.Exists(modelPath), "Missing corpus model: " + relative);
            var unicharset = LoadModelUnicharset(modelPath, relative);
            var expectedPath = Path.Combine(reference, "dumps", setName, language + ".unicharset.txt");
            Assert.True(File.Exists(expectedPath), "Missing native unicharset dump: " + expectedPath);
            var expected = File.ReadAllBytes(expectedPath);
            var actual = UnicharsetDump.Build(unicharset);
            if (!expected.AsSpan().SequenceEqual(actual.AsSpan()))
            {
                var firstDifference = 0;
                while (firstDifference < Math.Min(expected.Length, actual.Length) && expected[firstDifference] == actual[firstDifference])
                {
                    firstDifference++;
                }
                Assert.Fail(relative + ": unicharset dump differs at byte " + firstDifference +
                    " (expected length " + expected.Length + ", actual length " + actual.Length + ").");
            }
            checkedModels++;
            checkedIds += unicharset.size();
        }
        Assert.Equal(12, checkedModels);
        output.WriteLine("Checked " + checkedModels + " models and " + checkedIds + " unichar ids.");
    }

    /// <summary>encode_string and step against the native harness on every corpus model.</summary>
    [Fact]
    public void EncodeStringMatchesNativeHarness()
    {
        var corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        var reference = Environment.GetEnvironmentVariable("TESS_UNICHARSET_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_CORPUS_DIR and TESS_UNICHARSET_REFERENCE are required in CI.");
            }
            output.WriteLine("Corpus or unicharset reference is not available; checks are skipped locally.");
            return;
        }

        var checkedModels = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var modelPath = Path.Combine(corpus, relative);
            Assert.True(File.Exists(modelPath), "Missing corpus model: " + relative);
            var unicharset = LoadModelUnicharset(modelPath, relative);
            var expectedPath = Path.Combine(reference, "encode", setName + "_" + language + ".txt");
            Assert.True(File.Exists(expectedPath), "Missing native encode reference: " + expectedPath);
            var expected = File.ReadAllText(expectedPath);
            var actual = BuildEncodeReport(unicharset);
            Assert.True(string.Equals(expected, actual, StringComparison.Ordinal),
                relative + ": encode report differs.\nExpected:\n" + expected + "\nActual:\n" + actual);
            checkedModels++;
        }
        Assert.Equal(12, checkedModels);
    }

    // Loads the lstm-unicharset component of a traineddata file through
    // TessdataManager, the way LSTMRecognizer::LoadCharsets does.
    private static UNICHARSET LoadModelUnicharset(string modelPath, string relative)
    {
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + relative);
        Assert.True(manager.IsLSTMAvailable(), relative + " has no LSTM model.");
        var componentFile = new TFile();
        Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM_UNICHARSET, componentFile), "Could not read the lstm-unicharset of " + relative);
        var component = new byte[componentFile.RemainingBytes];
        Assert.Equal(component.Length, componentFile.Read(component));
        var unicharset = new UNICHARSET();
        Assert.True(unicharset.load_from_inmemory_file(component), "Could not load the lstm-unicharset of " + relative);
        return unicharset;
    }

    // The encode report lines, in the harness format: for every probe an
    // E line for giveUpOnFailure true and false, then an S line for step.
    private static string BuildEncodeReport(UNICHARSET unicharset)
    {
        var builder = new StringBuilder();
        foreach (var probe in EncodeProbes)
        {
            var hex = probe.Length == 0 ? "-" : Convert.ToHexString(probe).ToLowerInvariant();
            foreach (var giveUp in new[] { true, false })
            {
                var encoding = new List<int>();
                var lengths = new List<byte>();
                var ok = unicharset.encode_string(probe.AsSpan(), giveUp, encoding, lengths, out var encodedLength);
                builder.Append("E ");
                builder.Append(hex);
                builder.Append(' ');
                builder.Append(giveUp ? '1' : '0');
                builder.Append(' ');
                builder.Append(ok ? '1' : '0');
                builder.Append(' ');
                builder.Append(encodedLength.ToString(CultureInfo.InvariantCulture));
                builder.Append(' ');
                builder.Append(encoding.Count == 0 ? "-" : string.Join(",", encoding.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture))));
                builder.Append(' ');
                builder.Append(lengths.Count == 0 ? "-" : string.Join(",", lengths.ConvertAll(length => length.ToString(CultureInfo.InvariantCulture))));
                builder.Append('\n');
            }
            builder.Append("S ");
            builder.Append(hex);
            builder.Append(' ');
            builder.Append(unicharset.step(probe.AsSpan()).ToString(CultureInfo.InvariantCulture));
            builder.Append('\n');
        }
        return builder.ToString();
    }

    // The 12 corpus models from tests/corpus.md: set name, language, path.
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
}
