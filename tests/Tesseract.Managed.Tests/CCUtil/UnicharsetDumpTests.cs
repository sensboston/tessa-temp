// Corpus checks for the UNICHARSET port (docs/MILESTONES.md M0.10):
// the managed unicharset.txt dump of every corpus model must match the
// native tessdump output byte for byte, and encode_string must match the
// native harness (tests/native/unicharset/harness.cpp) on multi-script
// and unknown-symbol probes. Both references are built by the reference
// CI job from the oracle tessdump and an upstream 5.5.5 harness.
//
// Two further harness modes pin the branches the corpus probes cannot
// reach: synthetic unicharsets whose ambiguous prefixes segment
// several ways to the same longest prefix (the strict > in the
// recursive encode_string decides), and property transfers (CopyFrom
// of every corpus model, AppendOtherUnicharset pairs, and synthetic
// transfers where the other_case/mirror counterpart is absent from
// the target) whose dumps must match the native ones byte for byte.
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
            var actual = BuildEncodeReport(unicharset, EncodeProbes);
            Assert.True(string.Equals(expected, actual, StringComparison.Ordinal),
                relative + ": encode report differs.\nExpected:\n" + expected + "\nActual:\n" + actual);
            checkedModels++;
        }
        Assert.Equal(12, checkedModels);
    }

    // Synthetic encode probes, per set, mirroring PrintSyntheticEncode
    // in the native harness. Every set has multi-character entries
    // over their own letters, and the probes stop on the unknown '#'
    // after an ambiguous prefix (or encode fully, as a control), so
    // equal-length segmentations of the longest prefix compete and
    // the first-found one must win.
    private static readonly byte[][] Amb1Probes =
    {
        Encoding.UTF8.GetBytes("abc#"),
        Encoding.UTF8.GetBytes("abc"),
        Encoding.UTF8.GetBytes("ab#"),
        Encoding.UTF8.GetBytes("abbc#"),
        Encoding.UTF8.GetBytes("xabc#"),
        Encoding.UTF8.GetBytes("abc#ab"),
        Encoding.UTF8.GetBytes("a#"),
        Encoding.UTF8.GetBytes("#a"),
        Array.Empty<byte>(),
        Encoding.UTF8.GetBytes("abcabc#")
    };

    private static readonly byte[][] Ffi1Probes =
    {
        Encoding.UTF8.GetBytes("ffi#"),
        Encoding.UTF8.GetBytes("ffi"),
        Encoding.UTF8.GetBytes("ff#"),
        Encoding.UTF8.GetBytes("fi#"),
        Encoding.UTF8.GetBytes("fif#"),
        Encoding.UTF8.GetBytes("iffi#")
    };

    private static readonly byte[][] Ffi2Probes =
    {
        Encoding.UTF8.GetBytes("ffi#"),
        Encoding.UTF8.GetBytes("ffi"),
        Encoding.UTF8.GetBytes("ff#"),
        Encoding.UTF8.GetBytes("fi#"),
        Encoding.UTF8.GetBytes("iffi#")
    };

    private static readonly byte[][] LigProbes =
    {
        Encoding.UTF8.GetBytes("afi#"),
        new byte[] { 0xEF, 0xAC, 0x81, (byte)'#' },
        new byte[] { (byte)'a', 0xEF, 0xAC, 0x81, (byte)'#' },
        new byte[] { 0xEF, 0xAC, 0x81, (byte)'f', (byte)'i', (byte)'#' },
        Encoding.UTF8.GetBytes("affine"),
        new byte[] { 0xEF, 0xAC, 0x81, (byte)'i', (byte)'n', (byte)'e' }
    };

    private static readonly byte[][] NgramProbes =
    {
        Encoding.UTF8.GetBytes("the#"),
        Encoding.UTF8.GetBytes("thea#"),
        Encoding.UTF8.GetBytes("heat#"),
        Encoding.UTF8.GetBytes("the")
    };

    // Cyrillic а (D0 B0), б (D0 B1), в (D0 B2) probes.
    private static readonly byte[][] MultiProbes =
    {
        new byte[] { 0xD0, 0xB0, 0xD0, 0xB1, 0xD0, 0xB2, (byte)'#' },
        new byte[] { 0xD0, 0xB0, 0xD0, 0xB1, 0xD0, 0xB2 },
        new byte[] { 0xD0, 0xB1, 0xD0, 0xB0, (byte)'#' },
        new byte[] { 0xD0, 0xB0, 0xD0, 0xB1, 0xD0, 0xB1, 0xD0, 0xB0, (byte)'#' }
    };

    /// <summary>Synthetic encode_string sets against the native harness.</summary>
    [Fact]
    public void SyntheticEncodeMatchesNativeHarness()
    {
        var reference = Environment.GetEnvironmentVariable("TESS_UNICHARSET_REFERENCE");
        if (string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_UNICHARSET_REFERENCE is required in CI.");
            }
            output.WriteLine("Unicharset reference is not available; checks are skipped locally.");
            return;
        }

        var expectedPath = Path.Combine(reference, "synthetic", "encode.txt");
        Assert.True(File.Exists(expectedPath), "Missing native synthetic encode reference: " + expectedPath);
        var expected = File.ReadAllText(expectedPath);
        var actual = BuildSyntheticEncodeReport();
        Assert.True(string.Equals(expected, actual, StringComparison.Ordinal),
            "Synthetic encode report differs.\nExpected:\n" + expected + "\nActual:\n" + actual);
    }

    // The synthetic encode report: a SET header per set, then its E/S
    // lines. The set builders are SyntheticUnicharsets; the native
    // harness builds the same sets in PrintSyntheticEncode.
    private static string BuildSyntheticEncodeReport()
    {
        var sets = new (string Name, UNICHARSET Set, byte[][] Probes)[]
        {
            ("amb1", SyntheticUnicharsets.BuildAmb1(), Amb1Probes),
            ("ffi1", SyntheticUnicharsets.BuildFfi1(), Ffi1Probes),
            ("ffi2", SyntheticUnicharsets.BuildFfi2(), Ffi2Probes),
            ("lig", SyntheticUnicharsets.BuildLig(), LigProbes),
            ("ngram", SyntheticUnicharsets.BuildNgram(), NgramProbes),
            ("multi", SyntheticUnicharsets.BuildMulti(), MultiProbes)
        };
        var builder = new StringBuilder();
        foreach (var (name, set, probes) in sets)
        {
            builder.Append("SET " + name + " size=" + set.size().ToString(CultureInfo.InvariantCulture) + "\n");
            builder.Append(BuildEncodeReport(set, probes));
        }
        return builder.ToString();
    }

    /// <summary>CopyFrom and AppendOtherUnicharset dumps against the native harness.</summary>
    [Fact]
    public void CorpusAndSyntheticOpsMatchNativeHarness()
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

        var expectedPath = Path.Combine(reference, "synthetic", "ops.txt");
        Assert.True(File.Exists(expectedPath), "Missing native ops reference: " + expectedPath);
        var expected = File.ReadAllBytes(expectedPath);

        var actual = new List<byte>();
        // CopyFrom of every corpus model (the tessedit.cpp init path):
        // the copy's dump must match the native copy's dump.
        var checkedModels = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var src = LoadModelUnicharset(Path.Combine(corpus, relative), relative);
            var copy = new UNICHARSET();
            copy.CopyFrom(src);
            AppendOp(actual, "OP COPY " + setName + "_" + language + "\n", copy);
            checkedModels++;
        }
        Assert.Equal(12, checkedModels);

        // AppendOtherUnicharset on a non-empty base with partial
        // overlap; the appended characters take their properties from
        // the source with other_case/mirror remapped.
        var checkedPairs = 0;
        foreach (var (baseSet, baseLang, srcSet, srcLang) in CorpusAppendPairs())
        {
            var baseRelative = Path.Combine("models", baseSet, baseLang + ".traineddata");
            var srcRelative = Path.Combine("models", srcSet, srcLang + ".traineddata");
            var baseUnicharset = LoadModelUnicharset(Path.Combine(corpus, baseRelative), baseRelative);
            var srcUnicharset = LoadModelUnicharset(Path.Combine(corpus, srcRelative), srcRelative);
            baseUnicharset.AppendOtherUnicharset(srcUnicharset);
            AppendOp(actual, "OP APPEND " + baseSet + "_" + baseLang + " " + srcSet + "_" + srcLang + "\n", baseUnicharset);
            checkedPairs++;
        }
        Assert.Equal(8, checkedPairs);

        // Synthetic transfers where the other_case/mirror counterpart
        // is absent from the target, so PartialSetPropertiesFromOther
        // falls back to the character itself.
        var propsTarget = SyntheticUnicharsets.BuildSetPropsTarget();
        propsTarget.SetPropertiesFromOther(SyntheticUnicharsets.BuildSetPropsSource());
        AppendOp(actual, "OP SYNTHETIC_SETPROPS\n", propsTarget);
        var appendBase = SyntheticUnicharsets.BuildAppendBase();
        appendBase.AppendOtherUnicharset(SyntheticUnicharsets.BuildAppendSrc());
        AppendOp(actual, "OP SYNTHETIC_APPEND\n", appendBase);

        var actualBytes = actual.ToArray();
        if (!expected.AsSpan().SequenceEqual(actualBytes.AsSpan()))
        {
            var firstDifference = 0;
            while (firstDifference < Math.Min(expected.Length, actualBytes.Length) && expected[firstDifference] == actualBytes[firstDifference])
            {
                firstDifference++;
            }
            Assert.Fail("Ops dumps differ at byte " + firstDifference +
                " (expected length " + expected.Length + ", actual length " + actualBytes.Length + ").");
        }
        output.WriteLine("Checked " + checkedModels + " CopyFrom dumps, " + checkedPairs + " AppendOtherUnicharset dumps and 2 synthetic transfers.");
    }

    // One ops entry: the OP header line plus the unicharset dump.
    private static void AppendOp(List<byte> output, string header, UNICHARSET unicharset)
    {
        output.AddRange(Encoding.ASCII.GetBytes(header));
        output.AddRange(UnicharsetDump.Build(unicharset));
    }

    // AppendOtherUnicharset pairs (base set/lang, source set/lang),
    // mirroring RunOps in the native harness.
    private static IEnumerable<(string BaseSet, string BaseLang, string SrcSet, string SrcLang)> CorpusAppendPairs()
    {
        yield return ("tessdata_fast", "eng", "tessdata_fast", "deu");
        yield return ("tessdata_fast", "rus", "tessdata_fast", "eng");
        yield return ("tessdata_fast", "ara", "tessdata_fast", "hin");
        yield return ("tessdata_fast", "chi_sim", "tessdata_fast", "eng");
        yield return ("tessdata_fast", "deu", "tessdata_fast", "rus");
        yield return ("tessdata_best", "eng", "tessdata_best", "ara");
        yield return ("tessdata_best", "hin", "tessdata_best", "chi_sim");
        yield return ("tessdata_best", "chi_sim", "tessdata_best", "rus");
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
    private static string BuildEncodeReport(UNICHARSET unicharset, IReadOnlyList<byte[]> probes)
    {
        var builder = new StringBuilder();
        foreach (var probe in probes)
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
