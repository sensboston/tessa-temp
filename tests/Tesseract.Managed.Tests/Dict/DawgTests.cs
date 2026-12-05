// Port of unittest/dawg_test.cc (DawgTest.TestMatching and the word list round trip of
// DawgTest.TestDawgConversion) and unit tests of Dawg, SquishedDawg, DawgPosition,
// DawgPositionVector, ObjectCache and DawgCache. No native reference is needed here, so
// these tests run in the kernels job on every OS. The comparisons with the native
// dawg2wordlist, wordlist2dawg and the dawg harness are in DawgReferenceTests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Dict;

namespace Tesseract.Tests.Dict;

// Some tests install a TessLog sink, which is global: run them one at a time with the others that do.
[Collection("TessLog")]
public sealed class DawgTests
{
    // The unicharset and the word list of the upstream test/testing directory (pinned
    // revision 232ff181c66516116ec0e84c4963f70de15050fd), copied to the test output.
    internal static string TestFile(string name) => Path.Combine(AppContext.BaseDirectory, "dict", name);

    internal static UNICHARSET LoadEngUnicharset()
    {
        var unicharset = new UNICHARSET();
        Assert.True(unicharset.load_from_file(TestFile("eng.unicharset")));
        return unicharset;
    }

    internal static HashSet<string> LoadWordlist(string path)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllText(path, new UTF8Encoding(false)).Split('\n'))
        {
            // Remove trailing line terminators from line (a missing last line is not a word).
            var trimmed = line.TrimEnd('\n', '\r');
            words.Add(trimmed);
        }
        // getline does not return the empty text after the last newline.
        words.Remove(string.Empty);
        return words;
    }

    internal static HashSet<string> IterateUtf8(Dawg dawg, UNICHARSET unicharset)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        dawg.iterate_words(unicharset, (byte[] word) => words.Add(Encoding.UTF8.GetString(word)));
        return words;
    }

    // dawg_test.cc: DawgTest.TestMatching.
    [Fact]
    public void TestMatching()
    {
        var unicharset = LoadEngUnicharset();
        var trie = new Trie(DawgType.DAWG_TYPE_WORD, "basic_dawg", PermuterType.NGRAM_PERM, unicharset.size(), 0);
        var space_apos = new WERD_CHOICE(" '", unicharset);
        trie.add_word_to_dawg(space_apos);

        var space = new WERD_CHOICE(" ", unicharset);

        // partial match ok - then good!
        Assert.True(trie.prefix_in_dawg(space, false));
        // require complete match - not present.
        Assert.False(trie.word_in_dawg(space));
        Assert.False(trie.prefix_in_dawg(space, true));

        // partial or complete match ok for full word:
        Assert.True(trie.prefix_in_dawg(space_apos, false));
        Assert.True(trie.word_in_dawg(space_apos));
        Assert.True(trie.prefix_in_dawg(space_apos, true));
    }

    // dawg_test.cc: DawgTest.TestDawgConversion, with the trie in place of the wordlist2dawg
    // and dawg2wordlist programs: the word list of the upstream test goes into a Trie, which
    // gives the original words back, and into a squished dawg (written by the test builder),
    // which gives them back too. The native programs are used on the same file in
    // DawgReferenceTests.TestDawgConversionWithNativeTools.
    [Fact]
    public void TestDawgConversion()
    {
        var unicharset = LoadEngUnicharset();
        var original = LoadWordlist(TestFile("eng.wordlist.clean.freq"));
        Assert.True(original.Count > 50);

        var trie = new Trie(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, unicharset.size(), 0);
        Assert.True(trie.read_and_add_word_list(TestFile("eng.wordlist.clean.freq"), unicharset, Trie.RTLReversePolicy.RRP_DO_NO_REVERSE));
        Assert.Equal(original, IterateUtf8(trie, unicharset));

        var ids = original.Select(w => new WERD_CHOICE(w, unicharset).unichar_ids().ToArray()).ToList();
        var bytes = SquishedDawgBuilder.Build(ids, unicharset.size());
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        var file = new TFile();
        Assert.True(file.Open(bytes));
        Assert.True(dawg.Load(file));
        Assert.Equal(original, IterateUtf8(dawg, unicharset));
        foreach (var word in original)
        {
            Assert.True(dawg.word_in_dawg(new WERD_CHOICE(word, unicharset)), word);
            Assert.True(trie.word_in_dawg(new WERD_CHOICE(word, unicharset)), word);
        }
        Assert.False(dawg.word_in_dawg(new WERD_CHOICE("zzzzzz", unicharset)));
        Assert.False(dawg.word_in_dawg(new WERD_CHOICE("Thex", unicharset)));
        // A proper prefix of a word is a prefix, not a word.
        Assert.True(dawg.prefix_in_dawg(new WERD_CHOICE("Contac", unicharset), false));
        Assert.False(dawg.prefix_in_dawg(new WERD_CHOICE("Contac", unicharset), true));
    }

    [Fact]
    public void SquishedDawgBigEndianData()
    {
        var unicharset = LoadEngUnicharset();
        var words = new[] { "the", "then", "this", "a" };
        var ids = words.Select(w => new WERD_CHOICE(w, unicharset).unichar_ids().ToArray()).ToList();
        var bytes = SquishedDawgBuilder.Build(ids, unicharset.size(), bigEndian: true);
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        var file = new TFile();
        Assert.True(file.Open(bytes));
        file.SetSwap(true);
        Assert.True(dawg.Load(file));
        Assert.Equal(new HashSet<string>(words), IterateUtf8(dawg, unicharset));
        Assert.Equal(DawgType.DAWG_TYPE_WORD, dawg.type());
        Assert.Equal("eng", dawg.lang());
        Assert.Equal(PermuterType.SYSTEM_DAWG_PERM, dawg.permuter());
        Assert.True(dawg.NumEdges() >= words.Length);
    }

    // edge_char_of, next_node, end_of_word, edge_letter and unichar_ids_of on the squished
    // dawg: a walk of one word through the root (binary search) and below it (linear search).
    [Fact]
    public void SquishedDawgEdgeWalk()
    {
        var unicharset = LoadEngUnicharset();
        var words = new[] { "to", "tom", "top" };
        var ids = words.Select(w => new WERD_CHOICE(w, unicharset).unichar_ids().ToArray()).ToList();
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        var file = new TFile();
        Assert.True(file.Open(SquishedDawgBuilder.Build(ids, unicharset.size())));
        Assert.True(dawg.Load(file));

        var t = unicharset.unichar_to_id("t");
        var o = unicharset.unichar_to_id("o");
        var m = unicharset.unichar_to_id("m");
        var p = unicharset.unichar_to_id("p");
        var z = unicharset.unichar_to_id("z");

        Assert.Equal(Dawg.NO_EDGE, dawg.edge_char_of(0, z, false));
        var edgeT = dawg.edge_char_of(0, t, false);
        Assert.NotEqual(Dawg.NO_EDGE, edgeT);
        Assert.Equal(t, dawg.edge_letter(edgeT));
        Assert.False(dawg.end_of_word(edgeT));
        // "word_end" asks for an edge that ends a word: "t" does not.
        Assert.Equal(Dawg.NO_EDGE, dawg.edge_char_of(0, t, true));

        var node1 = dawg.next_node(edgeT);
        Assert.NotEqual(0, node1);
        var edgeO = dawg.edge_char_of(node1, o, false);
        Assert.NotEqual(Dawg.NO_EDGE, edgeO);
        Assert.True(dawg.end_of_word(edgeO));

        var node2 = dawg.next_node(edgeO);
        var children = new List<NodeChild>();
        dawg.unichar_ids_of(node2, children, false);
        Assert.Equal(new[] { m, p }.OrderBy(x => x), children.Select(c => c.unichar_id).OrderBy(x => x));
        Assert.All(children, c => Assert.True(dawg.end_of_word(c.edge_ref)));
        Assert.All(children, c => Assert.Equal(0, dawg.next_node(c.edge_ref)));

        children.Clear();
        dawg.unichar_ids_of(Dawg.NO_EDGE, children, false);
        Assert.Empty(children);
        children.Clear();
        dawg.unichar_ids_of(node2, children, true);
        Assert.Equal(2, children.Count);

        // The base class has no patterns and answers edge 0 for every loop edge query.
        Assert.Equal(0, dawg.pattern_loop_edge(edgeO, o, false));
        var patterns = new List<int>();
        dawg.unichar_id_to_patterns(t, unicharset, patterns);
        Assert.Empty(patterns);
    }

    [Fact]
    public void SquishedDawgRejectsMalformedData()
    {
        SquishedDawg New() => new SquishedDawg(DawgType.DAWG_TYPE_WORD, "eng", PermuterType.SYSTEM_DAWG_PERM, 0);
        bool Load(byte[] bytes)
        {
            var file = new TFile();
            Assert.True(file.Open(bytes));
            return New().Load(file);
        }

        // A one edge dawg that ends the word "1": letter 1, end of word and last edge, next 0.
        const int size = 100;
        var fsb = SquishedDawgBuilder.FlagStartBit(size);
        var good = new List<ulong> { (5UL << fsb) | 1UL | (1UL << fsb) };
        Assert.True(Load(SquishedDawgBuilder.Serialize(42, size, good)));

        // Truncated header, bad magic, bad unicharset size, no edges, too many edges.
        Assert.False(Load(new byte[] { 42 }));
        Assert.False(Load(SquishedDawgBuilder.Serialize(41, size, good)));
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, 0, good)));
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, MatchDefs.MAX_NUM_CLASSES + 1, good)));
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, new List<ulong>())));
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, good, declaredEdges: 50000001)));
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, good, declaredEdges: 2)));

        // The largest unicharset is accepted.
        var big = SquishedDawgBuilder.FlagStartBit(MatchDefs.MAX_NUM_CLASSES);
        Assert.True(Load(SquishedDawgBuilder.Serialize(42, MatchDefs.MAX_NUM_CLASSES, new List<ulong> { (1UL << big) | 1UL })));

        // A node run longer than unicharset_size + 1 edges without a last-edge marker.
        var usize = 2;
        var run = new List<ulong> { 0, 1, 0, 1 };
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, (uint)usize, run)));

        // A next node beyond the last edge, on a forward edge and on a backward edge.
        var outOfBounds = new List<ulong> { (9UL << (fsb + 3)) | (1UL << fsb) | 1UL };
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, outOfBounds)));
        var backward = new List<ulong> { (9UL << (fsb + 3)) | (2UL << fsb) | 1UL };
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, backward)));

        // A forward edge run that never reaches a last edge.
        var unterminated = new List<ulong> { 1UL, 2UL };
        Assert.False(Load(SquishedDawgBuilder.Serialize(42, size, unterminated)));
    }

    // dawg.cpp: iterate_words_rec refuses to follow a cycle of a malformed dawg.
    [Fact]
    public void IterateWordsStopsAtCycles()
    {
        // Node 0 is edge 0 (letter 1 to node 1), node 1 is edge 1 (letter 2 back to node 1):
        // a self loop. The loop edge ends a word, so every pass would print a word.
        const int size = 10;
        var fsb = SquishedDawgBuilder.FlagStartBit(size);
        var edges = new List<ulong>
        {
            (1UL << (fsb + 3)) | (1UL << fsb) | 1UL,
            (1UL << (fsb + 3)) | (5UL << fsb) | 2UL
        };
        var dawg = new SquishedDawg(DawgType.DAWG_TYPE_WORD, "x", PermuterType.SYSTEM_DAWG_PERM, 0);
        var file = new TFile();
        Assert.True(file.Open(SquishedDawgBuilder.Serialize(42, size, edges)));
        Assert.True(dawg.Load(file));
        var unicharset = new UNICHARSET();
        foreach (var c in new[] { "a", "b", "c" })
        {
            unicharset.unichar_insert(c);
        }
        var words = new List<IReadOnlyList<int>>();
        dawg.iterate_words(unicharset, (WERD_CHOICE w) => words.Add(w.unichar_ids().ToArray()));
        Assert.Single(words);
        Assert.Equal(new[] { 1, 2 }, words[0]);
    }

    // dawg.h: DawgPosition defaults, operator== and DawgPositionVector::add_unique.
    [Fact]
    public void DawgPositionAndVector()
    {
        var def = new DawgPosition();
        Assert.Equal(Dawg.NO_EDGE, def.dawg_ref);
        Assert.Equal(Dawg.NO_EDGE, def.punc_ref);
        Assert.Equal(-1, def.dawg_index);
        Assert.Equal(-1, def.punc_index);
        Assert.False(def.back_to_punc);

        var a = new DawgPosition(1, 5, 2, 7, false);
        Assert.True(a == new DawgPosition(1, 5, 2, 7, false));
        Assert.False(a == new DawgPosition(1, 5, 2, 7, true));
        Assert.False(a == new DawgPosition(1, 5, 2, 8, false));
        Assert.False(a == new DawgPosition(1, 6, 2, 7, false));
        Assert.False(a == new DawgPosition(0, 5, 2, 7, false));
        Assert.False(a == new DawgPosition(1, 5, 3, 7, false));

        var vec = new DawgPositionVector();
        Assert.True(vec.add_unique(a, false, "x"));
        Assert.False(vec.add_unique(new DawgPosition(1, 5, 2, 7, false), false, "x"));
        Assert.Single(vec);

        var log = new List<string>();
        TessLog.Sink = log.Add;
        try
        {
            Assert.True(vec.add_unique(new DawgPosition(-1, Dawg.NO_EDGE, 3, 9, true), true, "pos "));
        }
        finally
        {
            TessLog.Sink = null;
        }
        Assert.Contains("pos [-1, -1] [punc: 9 returned]\n", string.Concat(log));

        for (var i = 0; vec.Count < DawgPositionVector.kMaxPositions; i++)
        {
            Assert.True(vec.add_unique(new DawgPosition(0, i, 0, i, false), false, string.Empty));
        }
        Assert.False(vec.add_unique(new DawgPosition(0, 100000, 0, 100000, false), false, string.Empty));
        Assert.Equal(DawgPositionVector.kMaxPositions, vec.Count);
    }

    // object_cache.h: reference counting, a failed load is cached, DeleteUnusedObjects.
    [Fact]
    public void ObjectCacheCountsReferences()
    {
        var cache = new ObjectCache<string>();
        var loads = 0;
        string? Load()
        {
            loads++;
            return "object";
        }

        var first = cache.Get("a", Load);
        var second = cache.Get("a", Load);
        Assert.Same(first, second);
        Assert.Equal(1, loads);
        Assert.True(cache.Free(first));
        cache.DeleteUnusedObjects();
        // One reference is still held, so the object stays.
        Assert.Same(first, cache.Get("a", Load));
        Assert.Equal(1, loads);
        Assert.True(cache.Free(first));
        Assert.True(cache.Free(first));
        Assert.True(cache.Free(first));
        cache.DeleteUnusedObjects();
        Assert.NotNull(cache.Get("a", Load));
        Assert.Equal(2, loads);

        // A failed load leaves a null entry that is returned until the cache is cleaned.
        Assert.Null(cache.Get("bad", () => null));
        Assert.Null(cache.Get("bad", () => "late"));
        cache.DeleteUnusedObjects();
        Assert.Equal("late", cache.Get("bad", () => "late"));
        Assert.False(cache.Free(null));
        Assert.False(cache.Free("unknown"));
    }

    // dawg_cache.cpp: DawgCache::GetSquishedDawg loads every dawg component kind once and
    // shares it, FreeDawg and DeleteUnusedDawgs count references, other components give null.
    [Fact]
    public void DawgCacheLoadsAndSharesComponents()
    {
        var unicharset = LoadEngUnicharset();
        var ids = new[] { "to", "tom" }.Select(w => new WERD_CHOICE(w, unicharset).unichar_ids().ToArray()).ToList();
        var dawgBytes = SquishedDawgBuilder.Build(ids, unicharset.size());
        var components = new Dictionary<TessdataType, byte[]>
        {
            [TessdataType.TESSDATA_PUNC_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_LSTM_PUNC_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_SYSTEM_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_LSTM_SYSTEM_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_NUMBER_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_LSTM_NUMBER_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_BIGRAM_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_UNAMBIG_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_FREQ_DAWG] = dawgBytes,
            [TessdataType.TESSDATA_LSTM_RECODER] = dawgBytes,
            [TessdataType.TESSDATA_PFFMTABLE] = new byte[] { 1, 2, 3 }
        };
        var manager = new TessdataManager();
        Assert.True(manager.LoadMemBuffer("synthetic.traineddata", SyntheticTraineddata.Build(components)));
        Assert.Equal("synthetic.traineddata", manager.GetDataFileName());

        var cache = new DawgCache();
        var expected = new (TessdataType Type, DawgType Kind, PermuterType Permuter)[]
        {
            (TessdataType.TESSDATA_PUNC_DAWG, DawgType.DAWG_TYPE_PUNCTUATION, PermuterType.PUNC_PERM),
            (TessdataType.TESSDATA_LSTM_PUNC_DAWG, DawgType.DAWG_TYPE_PUNCTUATION, PermuterType.PUNC_PERM),
            (TessdataType.TESSDATA_SYSTEM_DAWG, DawgType.DAWG_TYPE_WORD, PermuterType.SYSTEM_DAWG_PERM),
            (TessdataType.TESSDATA_LSTM_SYSTEM_DAWG, DawgType.DAWG_TYPE_WORD, PermuterType.SYSTEM_DAWG_PERM),
            (TessdataType.TESSDATA_NUMBER_DAWG, DawgType.DAWG_TYPE_NUMBER, PermuterType.NUMBER_PERM),
            (TessdataType.TESSDATA_LSTM_NUMBER_DAWG, DawgType.DAWG_TYPE_NUMBER, PermuterType.NUMBER_PERM),
            (TessdataType.TESSDATA_BIGRAM_DAWG, DawgType.DAWG_TYPE_WORD, PermuterType.COMPOUND_PERM),
            (TessdataType.TESSDATA_UNAMBIG_DAWG, DawgType.DAWG_TYPE_WORD, PermuterType.SYSTEM_DAWG_PERM),
            (TessdataType.TESSDATA_FREQ_DAWG, DawgType.DAWG_TYPE_WORD, PermuterType.FREQ_DAWG_PERM)
        };
        foreach (var (type, kind, permuter) in expected)
        {
            var dawg = cache.GetSquishedDawg("eng", type, 0, manager);
            Assert.NotNull(dawg);
            Assert.Equal(kind, dawg!.type());
            Assert.Equal(permuter, dawg.permuter());
            Assert.Equal("eng", dawg.lang());
            Assert.Same(dawg, cache.GetSquishedDawg("eng", type, 0, manager));
            Assert.True(dawg.word_in_dawg(new WERD_CHOICE("tom", unicharset)));
        }

        // Components that are no dawgs, and missing components, give null.
        Assert.Null(cache.GetSquishedDawg("eng", TessdataType.TESSDATA_LSTM_RECODER, 0, manager));
        Assert.Null(cache.GetSquishedDawg("eng", TessdataType.TESSDATA_PFFMTABLE, 0, manager));
        Assert.Null(cache.GetSquishedDawg("eng", TessdataType.TESSDATA_CUBE_SYSTEM_DAWG, 0, manager));

        // Two references were taken for each dawg (Get twice). FreeDawg twice releases it.
        var punc = cache.GetSquishedDawg("eng", TessdataType.TESSDATA_PUNC_DAWG, 0, manager);
        Assert.True(cache.FreeDawg(punc));
        Assert.True(cache.FreeDawg(punc));
        Assert.True(cache.FreeDawg(punc));
        Assert.True(cache.FreeDawg(punc));
        cache.DeleteUnusedDawgs();
        var again = cache.GetSquishedDawg("eng", TessdataType.TESSDATA_PUNC_DAWG, 0, manager);
        Assert.NotNull(again);
        Assert.NotSame(punc, again);
        Assert.False(cache.FreeDawg(new SquishedDawg(DawgType.DAWG_TYPE_WORD, "x", PermuterType.NO_PERM, 0)));

        // A corrupt dawg component fails to load.
        var broken = new Dictionary<TessdataType, byte[]> { [TessdataType.TESSDATA_PUNC_DAWG] = new byte[] { 1, 2, 3, 4 } };
        var brokenManager = new TessdataManager();
        Assert.True(brokenManager.LoadMemBuffer("broken.traineddata", SyntheticTraineddata.Build(broken)));
        Assert.Null(new DawgCache().GetSquishedDawg("eng", TessdataType.TESSDATA_PUNC_DAWG, 0, brokenManager));
    }
}
