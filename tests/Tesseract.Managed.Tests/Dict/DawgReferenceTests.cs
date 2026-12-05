// Differential tests of the dictionary port against the native Tesseract 5.5.5 (M2.2):
//   - the full word list of every dawg component of the 12 corpus models, printed by the
//     managed iterate_words, equals the output of the native dawg2wordlist byte for byte;
//   - word_in_dawg, prefix_in_dawg, edge_char_of, next_node, unichar_ids_of and the other
//     edge accessors on those dawgs, and the node and edge structure of tries built from word
//     and pattern lists, equal the output of tests/native/dawg/harness.cpp (built on the real
//     dawg.cpp and trie.cpp);
//   - the round trip of unittest/dawg_test.cc with the native wordlist2dawg and dawg2wordlist.
// The reference files come from the reference CI job (TESS_DAWG_REFERENCE). In CI a missing
// reference fails the test; locally the test is skipped.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.CCStruct;
using Tesseract.Dict;
using Xunit.Abstractions;

namespace Tesseract.Tests.Dict;

public sealed class DawgReferenceTests
{
    private readonly ITestOutputHelper output;

    public DawgReferenceTests(ITestOutputHelper output) => this.output = output;

    // The dawg components, their type argument for the native harness and whether they use the
    // lstm-unicharset (dawg2wordlist needs the matching unicharset).
    private static readonly (TessdataType Type, string Kind, bool Lstm)[] DawgComponents =
    {
        (TessdataType.TESSDATA_PUNC_DAWG, "punc", false),
        (TessdataType.TESSDATA_SYSTEM_DAWG, "word", false),
        (TessdataType.TESSDATA_NUMBER_DAWG, "number", false),
        (TessdataType.TESSDATA_FREQ_DAWG, "word", false),
        (TessdataType.TESSDATA_BIGRAM_DAWG, "word", false),
        (TessdataType.TESSDATA_UNAMBIG_DAWG, "word", false),
        (TessdataType.TESSDATA_LSTM_PUNC_DAWG, "punc", true),
        (TessdataType.TESSDATA_LSTM_SYSTEM_DAWG, "word", true),
        (TessdataType.TESSDATA_LSTM_NUMBER_DAWG, "number", true)
    };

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

    // Returns false (and skips) when the reference is not available locally; fails in CI.
    private bool TryGetReference(out string corpus, out string reference)
    {
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        reference = Environment.GetEnvironmentVariable("TESS_DAWG_REFERENCE") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(reference))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_CORPUS_DIR and TESS_DAWG_REFERENCE are required in CI.");
            }
            output.WriteLine("Corpus or dawg reference is not available; checks are skipped locally.");
            return false;
        }
        return true;
    }

    private static TessdataManager OpenModel(string corpus, string relative)
    {
        var manager = new TessdataManager();
        var path = Path.Combine(corpus, relative);
        Assert.True(File.Exists(path), "Missing corpus model: " + relative);
        Assert.True(manager.Init(path), "Could not initialize " + relative);
        return manager;
    }

    private static byte[] ComponentBytes(TessdataManager manager, TessdataType type)
    {
        var file = new TFile();
        Assert.True(manager.GetComponent(type, file), "Could not read component " + type);
        var bytes = new byte[file.RemainingBytes];
        Assert.Equal(bytes.Length, file.Read(bytes));
        return bytes;
    }

    private static UNICHARSET LoadUnicharset(TessdataManager manager, bool lstm)
    {
        var bytes = ComponentBytes(manager, lstm ? TessdataType.TESSDATA_LSTM_UNICHARSET : TessdataType.TESSDATA_UNICHARSET);
        var unicharset = new UNICHARSET();
        Assert.True(unicharset.load_from_inmemory_file(bytes), "Could not load the unicharset");
        return unicharset;
    }

    private static SquishedDawg LoadDawg(TessdataManager manager, TessdataType type, string relative)
    {
        var file = new TFile();
        Assert.True(manager.GetComponent(type, file), "Could not read component " + type);
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        Assert.True(dawg.Load(file), relative + ": cannot load " + type);
        return dawg;
    }

    private static string Describe(string relative, TessdataType type)
    {
        return relative + " " + TessdataManager.SuffixForType(type);
    }

    private static string NativeName(string setName, string language, TessdataType type)
    {
        return setName + "_" + language + "." + TessdataManager.SuffixForType(type) + ".txt";
    }

    // The first line where the texts differ, for the failure message.
    private static string FirstDifference(string expected, string actual)
    {
        var e = expected.Split('\n');
        var a = actual.Split('\n');
        var n = Math.Min(e.Length, a.Length);
        for (var i = 0; i < n; i++)
        {
            if (!string.Equals(e[i], a[i], StringComparison.Ordinal))
            {
                return "line " + (i + 1) + "\n  native:  " + Truncate(e[i]) + "\n  managed: " + Truncate(a[i]);
            }
        }
        return "line counts differ: native " + e.Length + ", managed " + a.Length;
    }

    private static string Truncate(string line) => line.Length <= 300 ? line : line.Substring(0, 300) + "...";

    // dawg2wordlist: every word of the dawg, one per line.
    private static byte[] WordList(Dawg dawg, UNICHARSET unicharset, out long words)
    {
        using var stream = new MemoryStream();
        long count = 0;
        dawg.iterate_words(unicharset, (byte[] word) =>
        {
            stream.Write(word, 0, word.Length);
            stream.WriteByte((byte)'\n');
            count++;
        });
        words = count;
        return stream.ToArray();
    }

    private static string FirstByteDifference(byte[] expected, byte[] actual)
    {
        var n = Math.Min(expected.Length, actual.Length);
        var i = 0;
        while (i < n && expected[i] == actual[i])
        {
            i++;
        }
        return "first difference at byte " + i + " (native " + expected.Length + " bytes, managed " + actual.Length + " bytes)";
    }

    /// <summary>
    /// MILESTONES M2.2: the word list of every dawg of every corpus model equals the native
    /// dawg2wordlist output, byte for byte.
    /// </summary>
    [Fact]
    public void WordListsMatchNativeDawg2Wordlist()
    {
        if (!TryGetReference(out var corpus, out var reference))
        {
            return;
        }

        var components = 0;
        long totalWords = 0;
        var expectedFiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var manager = OpenModel(corpus, relative);
            foreach (var (type, _, lstm) in DawgComponents)
            {
                var name = NativeName(setName, language, type);
                var nativePath = Path.Combine(reference, "wordlists", name);
                if (!manager.IsComponentAvailable(type))
                {
                    Assert.False(File.Exists(nativePath), Describe(relative, type) + ": native has a word list for a component that is absent");
                    continue;
                }
                expectedFiles.Add(name);
                Assert.True(File.Exists(nativePath), "Missing native word list: " + nativePath);
                var unicharset = LoadUnicharset(manager, lstm);
                var dawg = LoadDawg(manager, type, relative);
                var actual = WordList(dawg, unicharset, out var words);
                var expected = File.ReadAllBytes(nativePath);
                if (!expected.AsSpan().SequenceEqual(actual.AsSpan()))
                {
                    Assert.Fail(Describe(relative, type) + ": word list differs, " + FirstByteDifference(expected, actual));
                }
                components++;
                totalWords += words;
            }
        }
        var nativeFiles = Directory.GetFiles(Path.Combine(reference, "wordlists")).Select(Path.GetFileName).ToList();
        Assert.Equal(expectedFiles.OrderBy(x => x, StringComparer.Ordinal), nativeFiles.OrderBy(x => x, StringComparer.Ordinal)!);
        // Every model has the three lstm dawgs.
        Assert.True(components >= 36, "Only " + components + " dawg components were compared.");
        output.WriteLine("Compared " + components + " dawg components, " + totalWords + " words, with dawg2wordlist.");
    }

    /// <summary>
    /// word_in_dawg and prefix_in_dawg for every word and for random non-words, and the edge
    /// walks (edge_char_of, next_node, unichar_ids_of, end_of_word, edge_letter) from random
    /// positions, equal the native harness on the same dawgs.
    /// </summary>
    [Fact]
    public void SquishedDawgMatchesNativeHarness()
    {
        if (!TryGetReference(out var corpus, out var reference))
        {
            return;
        }

        var components = 0;
        long cases = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var manager = OpenModel(corpus, relative);
            foreach (var (type, kind, lstm) in DawgComponents)
            {
                if (!manager.IsComponentAvailable(type))
                {
                    continue;
                }
                var nativePath = Path.Combine(reference, "squished", NativeName(setName, language, type));
                Assert.True(File.Exists(nativePath), "Missing native harness output: " + nativePath);
                var unicharset = LoadUnicharset(manager, lstm);
                var dawg = LoadDawg(manager, type, relative);
                var probe = DawgProbe.Squished(unicharset, dawg, kind);
                var expected = File.ReadAllText(nativePath, new UTF8Encoding(false));
                if (!string.Equals(expected, probe.Text, StringComparison.Ordinal))
                {
                    Assert.Fail(Describe(relative, type) + ": harness output differs at " + FirstDifference(expected, probe.Text));
                }
                components++;
                cases += probe.Cases;
            }
        }
        Assert.True(components >= 36, "Only " + components + " dawg components were compared.");
        output.WriteLine("Compared " + components + " dawg components, " + cases + " words, probes and walk steps, with the native harness.");
    }

    /// <summary>
    /// Tries built from a fixed word list (three reverse policies), from words of the model
    /// dawg, from a fixed pattern list and from patterns made of those words have the same
    /// nodes and edges as the native trie, and answer the same probes and walks.
    /// </summary>
    [Fact]
    public void TrieMatchesNativeHarness()
    {
        if (!TryGetReference(out var corpus, out var reference))
        {
            return;
        }

        var fixedWords = DawgTests.TestFile("fixed_words.txt");
        var fixedPatterns = DawgTests.TestFile("fixed_patterns.txt");
        Assert.True(File.Exists(fixedWords) && File.Exists(fixedPatterns));
        var models = 0;
        long cases = 0;
        foreach (var (relative, setName, language) in CorpusModels())
        {
            var manager = OpenModel(corpus, relative);
            var prefix = Path.Combine(reference, "trie", setName + "_" + language);
            var nativePath = prefix + ".txt";
            Assert.True(File.Exists(nativePath), "Missing native trie output: " + nativePath);
            var probe = DawgProbe.Tries(
                () => LoadUnicharset(manager, true),
                fixedWords,
                fixedPatterns,
                prefix + ".words.txt",
                prefix + ".patterns.txt");
            var expected = File.ReadAllText(nativePath, new UTF8Encoding(false));
            if (!string.Equals(expected, probe.Text, StringComparison.Ordinal))
            {
                Assert.Fail(relative + ": trie output differs at " + FirstDifference(expected, probe.Text));
            }
            models++;
            cases += probe.Cases;
        }
        Assert.Equal(12, models);
        output.WriteLine("Compared the tries of " + models + " models (" + cases + " nodes, probes and walk steps) with the native harness.");
    }

    /// <summary>
    /// unittest/dawg_test.cc DawgTest.TestDawgConversion with the native tools: the word list
    /// is turned into a dawg by the native wordlist2dawg; the managed code reads that dawg and
    /// returns the original words, and the same list as the native dawg2wordlist.
    /// </summary>
    [Fact]
    public void TestDawgConversionWithNativeTools()
    {
        if (!TryGetReference(out _, out var reference))
        {
            return;
        }

        var dawgPath = Path.Combine(reference, "roundtrip", "eng.wordlist.clean.freq.dawg");
        var nativeListPath = Path.Combine(reference, "roundtrip", "eng.wordlist.clean.freq.roundtrip");
        Assert.True(File.Exists(dawgPath), "Missing native dawg: " + dawgPath);
        Assert.True(File.Exists(nativeListPath), "Missing native round trip word list: " + nativeListPath);

        var unicharset = DawgTests.LoadEngUnicharset();
        var original = DawgTests.LoadWordlist(DawgTests.TestFile("eng.wordlist.clean.freq"));
        var file = new TFile();
        Assert.True(file.Open(dawgPath));
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        Assert.True(dawg.Load(file));

        Assert.Equal(original, DawgTests.IterateUtf8(dawg, unicharset));
        var actual = WordList(dawg, unicharset, out _);
        var expected = File.ReadAllBytes(nativeListPath);
        Assert.True(expected.AsSpan().SequenceEqual(actual.AsSpan()), "round trip word list differs, " + FirstByteDifference(expected, actual));
        foreach (var word in original)
        {
            Assert.True(dawg.word_in_dawg(new WERD_CHOICE(word, unicharset)), word);
        }
        output.WriteLine("Round trip of " + original.Count + " words through the native wordlist2dawg.");
    }
}
