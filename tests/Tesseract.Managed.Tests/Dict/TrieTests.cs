// Unit tests of the Trie port (dict/trie.cpp): word insertion, prefixes and extensions,
// clear, word list and pattern list reading, reverse policies and the edge accessors. They
// need no native reference and run in the kernels job. The comparison of the node and edge
// structure with the native trie is in DawgReferenceTests.TrieMatchesNativeHarness.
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
public sealed class TrieTests : IDisposable
{
    private readonly List<string> temporaryFiles = new List<string>();

    public void Dispose()
    {
        foreach (var path in temporaryFiles)
        {
            File.Delete(path);
        }
    }

    private string WriteTemporary(byte[] content)
    {
        var path = Path.GetTempFileName();
        temporaryFiles.Add(path);
        File.WriteAllBytes(path, content);
        return path;
    }

    private string WriteTemporary(string content) => WriteTemporary(Encoding.UTF8.GetBytes(content));

    private static Trie NewTrie(UNICHARSET unicharset, DawgType type = DawgType.DAWG_TYPE_WORD)
    {
        return new Trie(type, "eng", PermuterType.USER_DAWG_PERM, unicharset.size(), 0);
    }

    // trie.cpp: add_word_to_dawg for a word that is a prefix of an existing word, an
    // extension of an existing word, or neither.
    [Fact]
    public void AddWordsPrefixesAndExtensions()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        var words = new[] { "abc", "abcd", "ab", "b", "abd", "bcd", "to", "tom", "top", "t" };
        foreach (var word in words)
        {
            Assert.True(trie.add_word_to_dawg(new WERD_CHOICE(word, unicharset)), word);
        }
        foreach (var word in words)
        {
            Assert.True(trie.word_in_dawg(new WERD_CHOICE(word, unicharset)), word);
        }
        foreach (var word in new[] { "a", "abcde", "c", "bc", "tomb", "tp" })
        {
            Assert.False(trie.word_in_dawg(new WERD_CHOICE(word, unicharset)), word);
        }
        // "a", "bc" and "tom" are prefixes of words only.
        Assert.True(trie.prefix_in_dawg(new WERD_CHOICE("a", unicharset), false));
        Assert.True(trie.prefix_in_dawg(new WERD_CHOICE("bc", unicharset), false));
        Assert.False(trie.prefix_in_dawg(new WERD_CHOICE("bce", unicharset), false));
        Assert.Equal(new HashSet<string>(words), DawgTests.IterateUtf8(trie, unicharset));

        // Adding a word again changes nothing.
        var edges = trie.num_edges_;
        Assert.True(trie.add_word_to_dawg(new WERD_CHOICE("abcd", unicharset)));
        Assert.Equal(edges, trie.num_edges_);
    }

    [Fact]
    public void InvalidWordsAreRejected()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        Assert.False(trie.add_word_to_dawg(new WERD_CHOICE(unicharset)));

        var negative = new WERD_CHOICE(unicharset);
        negative.append_unichar_id(-1, 1, 0.0f, 0.0f);
        Assert.False(trie.add_word_to_dawg(negative));
        var tooBig = new WERD_CHOICE(unicharset);
        tooBig.append_unichar_id(unicharset.size(), 1, 0.0f, 0.0f);
        Assert.False(trie.add_word_to_dawg(tooBig));
        Assert.Equal(0UL, trie.num_edges_);

        var word = new WERD_CHOICE("abc", unicharset);
        Assert.Throws<TessErrorException>(() => trie.add_word_to_dawg(word, new List<bool> { false }));
        Assert.True(trie.add_word_to_dawg(word, new List<bool> { false, true, false }));

        // A string with a character that is not in the unicharset gives an empty word.
        Assert.True(new WERD_CHOICE("ab中", unicharset).empty());
        Assert.False(trie.word_in_dawg(new WERD_CHOICE(unicharset)));
        Assert.True(trie.prefix_in_dawg(new WERD_CHOICE(unicharset), false));
        Assert.False(trie.prefix_in_dawg(new WERD_CHOICE(unicharset), true));
    }

    [Fact]
    public void ClearEmptiesTheTrie()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        Assert.True(trie.add_word_to_dawg(new WERD_CHOICE("hello", unicharset)));
        Assert.True(trie.word_in_dawg(new WERD_CHOICE("hello", unicharset)));
        Assert.NotEqual(0UL, trie.num_edges_);
        trie.clear();
        Assert.Equal(0UL, trie.num_edges_);
        Assert.False(trie.word_in_dawg(new WERD_CHOICE("hello", unicharset)));
        Assert.True(trie.add_word_to_dawg(new WERD_CHOICE("help", unicharset)));
        Assert.True(trie.word_in_dawg(new WERD_CHOICE("help", unicharset)));
        Assert.Equal(new HashSet<string> { "help" }, DawgTests.IterateUtf8(trie, unicharset));
    }

    // trie.h: next_node, end_of_word and edge_letter on NO_EDGE and on an empty trie.
    [Fact]
    public void EdgeAccessorsOnEmptyTrieAndNoEdge()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        Assert.Equal(Dawg.NO_EDGE, trie.next_node(Dawg.NO_EDGE));
        Assert.False(trie.end_of_word(Dawg.NO_EDGE));
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, trie.edge_letter(Dawg.NO_EDGE));
        Assert.Equal(Dawg.NO_EDGE, trie.pattern_loop_edge(Dawg.NO_EDGE, 3, false));
        Assert.Equal(Dawg.NO_EDGE, trie.edge_char_of(0, 3, false));
        Assert.Equal(Dawg.NO_EDGE, trie.edge_char_of(Dawg.NO_EDGE, 3, false));
        Assert.Equal(Dawg.NO_EDGE, trie.next_node(0));

        Assert.True(trie.add_word_to_dawg(new WERD_CHOICE("it", unicharset)));
        var i = unicharset.unichar_to_id("i");
        var t = unicharset.unichar_to_id("t");
        var edge = trie.edge_char_of(0, i, false);
        Assert.NotEqual(Dawg.NO_EDGE, edge);
        Assert.Equal(i, trie.edge_letter(edge));
        Assert.False(trie.end_of_word(edge));
        var node = trie.next_node(edge);
        Assert.NotEqual(0, node);
        var last = trie.edge_char_of(node, t, true);
        Assert.NotEqual(Dawg.NO_EDGE, last);
        Assert.True(trie.end_of_word(last));
        Assert.Equal(0, trie.next_node(last));
        Assert.Equal(Dawg.NO_EDGE, trie.edge_char_of(node, i, false));
    }

    // trie.cpp: print_node.
    [Fact]
    public void PrintNodeShowsTheEdges()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        Assert.True(trie.add_word_to_dawg(new WERD_CHOICE("it", unicharset)));
        var log = new List<string>();
        TessLog.Sink = log.Add;
        try
        {
            trie.print_node(0, 10);
            trie.print_node(Dawg.NO_EDGE, 10);
        }
        finally
        {
            TessLog.Sink = null;
        }
        var i = unicharset.unichar_to_id("i");
        Assert.Contains("0 (1 1): |1|F|" + i + "|", string.Concat(log));
    }

    // trie.cpp: read_word_list uses fgets with a 500 byte buffer, so a longer line is split,
    // line ends are removed, and a NUL byte ends the word.
    [Fact]
    public void ReadWordListFollowsFgets()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        var longLine = new string('a', 600);
        var content = Encoding.UTF8.GetBytes("one\r\ntwo\n\nthree\r\r\n" + longLine + "\nlast");
        var withNul = content.Concat(new byte[] { (byte)'\n', (byte)'x', 0, (byte)'y', (byte)'\n' }).ToArray();
        var words = new List<byte[]>();
        Assert.True(trie.read_word_list(WriteTemporary(withNul), words));
        var texts = words.Select(w => Encoding.UTF8.GetString(w)).ToList();
        Assert.Equal(new[] { "one", "two", string.Empty, "three", new string('a', 499), new string('a', 101), "last", "x" }, texts);
        Assert.False(trie.read_word_list(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid()), words));
        Assert.False(trie.read_and_add_word_list(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid()), unicharset, Trie.RTLReversePolicy.RRP_DO_NO_REVERSE));

        // An empty file has no words and adds nothing.
        var none = new List<byte[]>();
        Assert.True(trie.read_word_list(WriteTemporary(Array.Empty<byte>()), none));
        Assert.Empty(none);
    }

    // trie.cpp: read_and_add_word_list skips empty and unencodable lines and keeps the rest.
    [Fact]
    public void ReadAndAddWordListSkipsUnusableLines()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset);
        var path = WriteTemporary("abc\n\n中文\nab\nxyz\nabc\n");
        Assert.True(trie.read_and_add_word_list(path, unicharset, Trie.RTLReversePolicy.RRP_DO_NO_REVERSE));
        Assert.Equal(new HashSet<string> { "abc", "ab", "xyz" }, DawgTests.IterateUtf8(trie, unicharset));
    }

    private static UNICHARSET BuildRtlUnicharset()
    {
        var unicharset = new UNICHARSET();
        foreach (var c in new[] { "a", "b", "c", "א", "ב", "ג" })
        {
            unicharset.unichar_insert(c);
        }
        for (var id = 0; id < unicharset.size(); id++)
        {
            unicharset.set_mirror(id, id);
        }
        foreach (var c in new[] { "א", "ב", "ג" })
        {
            unicharset.set_direction(unicharset.unichar_to_id(c), UNICHARSET.Direction.U_RIGHT_TO_LEFT);
        }
        return unicharset;
    }

    // trie.cpp: add_word_list with the three reverse policies.
    [Fact]
    public void ReversePolicies()
    {
        var unicharset = BuildRtlUnicharset();
        var path = WriteTemporary("abc\nאבג\naא\n");

        bool Has(Trie trie, string text) => trie.word_in_dawg(new WERD_CHOICE(text, unicharset));

        var none = NewTrie(unicharset);
        Assert.True(none.read_and_add_word_list(path, unicharset, Trie.RTLReversePolicy.RRP_DO_NO_REVERSE));
        Assert.True(Has(none, "abc"));
        Assert.True(Has(none, "אבג"));
        Assert.True(Has(none, "aא"));
        Assert.False(Has(none, "גבא"));

        var ifRtl = NewTrie(unicharset);
        Assert.True(ifRtl.read_and_add_word_list(path, unicharset, Trie.RTLReversePolicy.RRP_REVERSE_IF_HAS_RTL));
        Assert.True(Has(ifRtl, "abc"));
        Assert.True(Has(ifRtl, "גבא"));
        Assert.True(Has(ifRtl, "אa"));
        Assert.False(Has(ifRtl, "אבג"));

        var force = NewTrie(unicharset);
        Assert.True(force.read_and_add_word_list(path, unicharset, Trie.RTLReversePolicy.RRP_FORCE_REVERSE));
        Assert.True(Has(force, "cba"));
        Assert.True(Has(force, "גבא"));
        Assert.False(Has(force, "abc"));
    }

    private static WERD_CHOICE Pattern(UNICHARSET unicharset, params int[] ids)
    {
        var word = new WERD_CHOICE(unicharset);
        foreach (var id in ids)
        {
            word.append_unichar_id(id, 1, 0.0f, 0.0f);
        }
        return word;
    }

    // trie.cpp: read_pattern_list needs initialize_patterns first.
    [Fact]
    public void PatternListNeedsInitializedPatterns()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset, DawgType.DAWG_TYPE_PATTERN);
        var path = WriteTemporary("\\d\\d\n");
        var log = new List<string>();
        TessLog.Sink = log.Add;
        try
        {
            Assert.False(trie.read_pattern_list(path, unicharset));
        }
        finally
        {
            TessLog.Sink = null;
        }
        Assert.Contains("please call initialize_patterns() before read_pattern_list()", string.Concat(log));

        var size = unicharset.size();
        trie.initialize_patterns(unicharset);
        Assert.Equal(size + 6, unicharset.size());
        Assert.False(trie.read_pattern_list(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid()), unicharset));
    }

    // trie.cpp: read_pattern_list syntax: classes, literal characters, repetitions, invalid lines.
    [Fact]
    public void PatternListSyntax()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset, DawgType.DAWG_TYPE_PATTERN);
        trie.initialize_patterns(unicharset);
        var alpha = unicharset.unichar_to_id(Trie.kAlphaPatternUnicode);
        var digit = unicharset.unichar_to_id(Trie.kDigitPatternUnicode);
        var alnum = unicharset.unichar_to_id(Trie.kAlphanumPatternUnicode);
        var punc = unicharset.unichar_to_id(Trie.kPuncPatternUnicode);
        var lower = unicharset.unichar_to_id(Trie.kLowerPatternUnicode);
        var upper = unicharset.unichar_to_id(Trie.kUpperPatternUnicode);
        var a = unicharset.unichar_to_id("a");
        var b = unicharset.unichar_to_id("b");
        var dash = unicharset.unichar_to_id("-");
        Assert.True(new[] { alpha, digit, alnum, punc, lower, upper }.Distinct().Count() == 6);

        var lines = string.Join("\n",
            "\\d\\d-\\d\\d",
            "a\\*b",
            "\\c\\*\\A",
            "\\n\\p\\a",
            "\\q",
            "ab\\",
            "中文",
            "\\d\\d-\\d\\d") + "\n";
        var log = new List<string>();
        TessLog.Sink = log.Add;
        try
        {
            Assert.True(trie.read_pattern_list(WriteTemporary(lines), unicharset));
        }
        finally
        {
            TessLog.Sink = null;
        }
        var text = string.Concat(log);
        Assert.Contains("Invalid user pattern \\q", text);
        Assert.Contains("Invalid user pattern ab\\", text);
        // A line that starts with a character outside the unicharset parses to an empty word
        // (step is 0, so it is not "invalid"), which the trie cannot hold.
        Assert.Contains("Error: failed to insert pattern '中文'", text);

        Assert.True(trie.word_in_dawg(Pattern(unicharset, digit, digit, dash, digit, digit)));
        Assert.True(trie.word_in_dawg(Pattern(unicharset, a, b)));
        Assert.True(trie.word_in_dawg(Pattern(unicharset, alpha, upper)));
        Assert.True(trie.word_in_dawg(Pattern(unicharset, alnum, punc, lower)));
        Assert.False(trie.word_in_dawg(Pattern(unicharset, digit, digit)));
        Assert.False(trie.word_in_dawg(Pattern(unicharset, a)));

        // The repeat marker is on the "a" edge of "a\*b" only (pattern_loop_edge).
        var edgeA = trie.edge_char_of(0, a, false);
        Assert.NotEqual(Dawg.NO_EDGE, edgeA);
        Assert.Equal(edgeA, trie.pattern_loop_edge(edgeA, a, false));
        Assert.Equal(Dawg.NO_EDGE, trie.pattern_loop_edge(edgeA, b, false));
        Assert.Equal(Dawg.NO_EDGE, trie.pattern_loop_edge(edgeA, a, true));
        var edgeB = trie.edge_char_of(trie.next_node(edgeA), b, true);
        Assert.NotEqual(Dawg.NO_EDGE, edgeB);
        Assert.Equal(Dawg.NO_EDGE, trie.pattern_loop_edge(edgeB, b, true));
        var edgeAlpha = trie.edge_char_of(0, alpha, false);
        Assert.Equal(edgeAlpha, trie.pattern_loop_edge(edgeAlpha, alpha, false));
    }

    // trie.cpp: unichar_id_to_patterns for letters, digits and punctuation.
    [Fact]
    public void UnicharIdToPatterns()
    {
        var unicharset = DawgTests.LoadEngUnicharset();
        var trie = NewTrie(unicharset, DawgType.DAWG_TYPE_PATTERN);
        trie.initialize_patterns(unicharset);
        var alpha = unicharset.unichar_to_id(Trie.kAlphaPatternUnicode);
        var digit = unicharset.unichar_to_id(Trie.kDigitPatternUnicode);
        var alnum = unicharset.unichar_to_id(Trie.kAlphanumPatternUnicode);
        var punc = unicharset.unichar_to_id(Trie.kPuncPatternUnicode);
        var lower = unicharset.unichar_to_id(Trie.kLowerPatternUnicode);
        var upper = unicharset.unichar_to_id(Trie.kUpperPatternUnicode);

        List<int> For(string c)
        {
            var vec = new List<int>();
            trie.unichar_id_to_patterns(unicharset.unichar_to_id(c), unicharset, vec);
            return vec;
        }

        Assert.Equal(new[] { alpha, alnum, lower }, For("a"));
        Assert.Equal(new[] { alpha, alnum, upper }, For("N"));
        Assert.Equal(new[] { digit, alnum }, For("5"));
        Assert.Equal(new[] { punc }, For("-"));
    }
}
