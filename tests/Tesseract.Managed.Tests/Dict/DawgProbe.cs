// Managed mirror of tests/native/dawg/harness.cpp: the same words, probes, walks and trie dumps,
// printed in the same format, so that the output can be compared with the native one as text.
// Keep the order of the random draws and the line formats in sync with the harness.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.CCStruct;
using Tesseract.Dict;

namespace Tesseract.Tests.Dict;

internal sealed class ProbeRng
{
    private ulong s;

    internal ProbeRng(ulong seed)
    {
        s = seed;
    }

    internal ulong Next()
    {
        unchecked
        {
            s += 0x9E3779B97F4A7C15UL;
            var z = s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    internal uint Below(long n)
    {
        return (uint)((Next() >> 11) % (uint)n);
    }
}

internal sealed class DawgProbe
{
    internal const ulong SquishedSeed = 0x5EED0001UL;
    internal const ulong TrieSeed = 0x5EED0002UL;
    internal const int NumProbes = 1500;
    internal const int NumWalks = 120;
    internal const int MaxSteps = 8;
    internal const int TrieProbes = 500;
    internal const int TrieWalks = 60;

    private readonly StringBuilder output = new StringBuilder();

    // The number of cases (words, probes and walks) written so far.
    internal long Cases { get; private set; }

    internal string Text => output.ToString();

    private static string Hex16(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

    private static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Ids(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0)
        {
            return "-";
        }
        return string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
    }

    private static WERD_CHOICE MakeWord(UNICHARSET u, IReadOnlyList<int> ids)
    {
        var w = new WERD_CHOICE(u);
        foreach (var id in ids)
        {
            w.append_unichar_id(id, 1, 0.0f, 0.0f);
        }
        return w;
    }

    private sealed class Fnv
    {
        internal ulong H = 0xcbf29ce484222325UL;

        internal void Byte(byte b)
        {
            unchecked
            {
                H ^= b;
                H *= 0x100000001b3UL;
            }
        }

        internal void Word(IReadOnlyList<int> ids, bool input, bool prefix)
        {
            foreach (var id in ids)
            {
                var v = unchecked((uint)id);
                for (var i = 0; i < 4; ++i)
                {
                    Byte((byte)(v >> (8 * i)));
                }
            }
            Byte(0xFF);
            Byte(input ? (byte)1 : (byte)0);
            Byte(prefix ? (byte)1 : (byte)0);
        }
    }

    private List<int[]> CollectWords(Dawg dawg, UNICHARSET u, string tag)
    {
        var words = new List<int[]>();
        dawg.iterate_words(u, (WERD_CHOICE w) => words.Add(w.unichar_ids().ToArray()));
        var fnv = new Fnv();
        long inHits = 0;
        long preHits = 0;
        foreach (var ids in words)
        {
            var w = MakeWord(u, ids);
            var input = dawg.word_in_dawg(w);
            var pre = dawg.prefix_in_dawg(w, false);
            inHits += input ? 1 : 0;
            preHits += pre ? 1 : 0;
            fnv.Word(ids, input, pre);
        }
        output.Append("WORDS ").Append(tag).Append(' ').Append(Num(words.Count)).Append(' ').Append(Hex16(fnv.H))
            .Append(' ').Append(Num(inHits)).Append(' ').Append(Num(preHits)).Append('\n');
        Cases += words.Count;
        return words;
    }

    private void PrintChildren(char kind, long node, List<NodeChild> children)
    {
        output.Append(kind).Append(' ').Append(Num(node)).Append(' ').Append(Num(children.Count));
        foreach (var c in children)
        {
            output.Append(' ').Append(Num(c.unichar_id)).Append(':').Append(Num(c.edge_ref));
        }
        output.Append('\n');
    }

    private void RunProbes(Dawg dawg, UNICHARSET u, int idRange, List<int[]> words, ProbeRng rng, int numProbes)
    {
        for (var i = 0; i < numProbes; ++i)
        {
            var ids = new List<int>();
            if (i % 2 == 0 || words.Count == 0)
            {
                var len = 1 + rng.Below(8);
                for (uint k = 0; k < len; ++k)
                {
                    ids.Add((int)rng.Below(idRange));
                }
            }
            else
            {
                ids.AddRange(words[(int)rng.Below(words.Count)]);
                var m = rng.Below(4);
                if (m == 0)
                {
                    var position = rng.Below(ids.Count);
                    ids[(int)position] = (int)rng.Below(idRange);
                }
                else if (m == 1)
                {
                    if (ids.Count > 1)
                    {
                        var newSize = (int)(1 + rng.Below(ids.Count - 1));
                        ids.RemoveRange(newSize, ids.Count - newSize);
                    }
                }
                else if (m == 2)
                {
                    ids.Add((int)rng.Below(idRange));
                }
                else
                {
                    if (ids.Count > 1)
                    {
                        ids.RemoveAt((int)rng.Below(ids.Count));
                    }
                }
            }
            var w = MakeWord(u, ids);
            output.Append("P ").Append(Num(ids.Count)).Append(' ').Append(Ids(ids)).Append(' ')
                .Append(dawg.word_in_dawg(w) ? '1' : '0').Append(' ')
                .Append(dawg.prefix_in_dawg(w, false) ? '1' : '0').Append(' ')
                .Append(dawg.prefix_in_dawg(w, true) ? '1' : '0').Append('\n');
            Cases++;
        }
    }

    private void RunWalks(Dawg dawg, int idRange, ProbeRng rng, int numWalks, Func<ProbeRng, long> pickStart)
    {
        for (var walk = 0; walk < numWalks; ++walk)
        {
            var node = walk % 3 == 0 ? 0 : pickStart(rng);
            output.Append("WALK ").Append(Num(walk)).Append(' ').Append(Num(node)).Append('\n');
            Cases++;
            for (var step = 0; step < MaxSteps; ++step)
            {
                var all = new List<NodeChild>();
                var ends = new List<NodeChild>();
                dawg.unichar_ids_of(node, all, false);
                dawg.unichar_ids_of(node, ends, true);
                PrintChildren('U', node, all);
                PrintChildren('V', node, ends);
                if (all.Count == 0)
                {
                    break;
                }
                var r = rng.Below(4);
                int id;
                bool wordEnd;
                long follow;
                if (r < 3)
                {
                    id = all[(int)rng.Below(all.Count)].unichar_id;
                    var e0 = dawg.edge_char_of(node, id, false);
                    var e1 = dawg.edge_char_of(node, id, true);
                    output.Append("E ").Append(Num(node)).Append(' ').Append(Num(id)).Append(" 0 ").Append(Num(e0)).Append('\n');
                    output.Append("E ").Append(Num(node)).Append(' ').Append(Num(id)).Append(" 1 ").Append(Num(e1)).Append('\n');
                    follow = e0;
                    wordEnd = false;
                }
                else
                {
                    id = (int)rng.Below(idRange);
                    wordEnd = rng.Below(2) == 1;
                    follow = dawg.edge_char_of(node, id, wordEnd);
                    output.Append("E ").Append(Num(node)).Append(' ').Append(Num(id)).Append(' ')
                        .Append(wordEnd ? '1' : '0').Append(' ').Append(Num(follow)).Append('\n');
                }
                Cases++;
                if (follow == Dawg.NO_EDGE)
                {
                    break;
                }
                output.Append("T ").Append(Num(follow)).Append(' ').Append(Num(dawg.edge_letter(follow))).Append(' ')
                    .Append(dawg.end_of_word(follow) ? '1' : '0').Append(' ').Append(Num(dawg.next_node(follow))).Append(' ')
                    .Append(Num(dawg.pattern_loop_edge(follow, id, false))).Append(' ')
                    .Append(Num(dawg.pattern_loop_edge(follow, id, wordEnd))).Append('\n');
                node = dawg.next_node(follow);
                if (node == 0)
                {
                    break;
                }
            }
        }
    }

    // harness.cpp: RunSquished.
    internal static DawgProbe Squished(UNICHARSET u, SquishedDawg dawg, string typeName)
    {
        var probe = new DawgProbe();
        probe.output.Append("SQUISHED ").Append(typeName).Append(" unicharset=").Append(Num(u.size()))
            .Append(" edges=").Append(dawg.NumEdges().ToString(CultureInfo.InvariantCulture)).Append('\n');
        var words = probe.CollectWords(dawg, u, "dawg");
        var rng = new ProbeRng(SquishedSeed);
        probe.RunProbes(dawg, u, u.size(), words, rng, NumProbes);
        probe.RunWalks(dawg, u.size(), rng, NumWalks, r =>
        {
            var e = (long)r.Below(dawg.NumEdges());
            return dawg.next_node(e);
        });
        return probe;
    }

    // harness.cpp: TrieProbe::Dump.
    private void Dump(Trie trie, string tag)
    {
        output.Append("TRIE ").Append(tag).Append('\n');
        output.Append("SIZES nodes=").Append(Num(trie.nodes_.Count)).Append(" edges=")
            .Append(trie.num_edges_.ToString(CultureInfo.InvariantCulture)).Append(" unicharset_size=")
            .Append(Num(trie.unicharset_size_)).Append(" freelist=").Append(Num(trie.root_back_freelist_.Count)).Append('\n');
        output.Append("PATTERNS ").Append(Num(trie.alpha_pattern_)).Append(' ').Append(Num(trie.digit_pattern_)).Append(' ')
            .Append(Num(trie.alphanum_pattern_)).Append(' ').Append(Num(trie.punc_pattern_)).Append(' ')
            .Append(Num(trie.lower_pattern_)).Append(' ').Append(Num(trie.upper_pattern_)).Append(' ')
            .Append(trie.initialized_patterns_ ? '1' : '0').Append('\n');
        output.Append("FREELIST");
        foreach (var index in trie.root_back_freelist_)
        {
            output.Append(' ').Append(Num(index));
        }
        output.Append('\n');
        for (var i = 0; i < trie.nodes_.Count; ++i)
        {
            output.Append("N ").Append(Num(i)).Append(" F");
            foreach (var edge in trie.nodes_[i].forward_edges)
            {
                output.Append(' ').Append(Hex16(edge));
            }
            output.Append(" B");
            foreach (var edge in trie.nodes_[i].backward_edges)
            {
                output.Append(' ').Append(Hex16(edge));
            }
            output.Append('\n');
        }
        Cases += trie.nodes_.Count;
    }

    // harness.cpp: RunTrie.
    private void RunTrie(Trie trie, UNICHARSET u, string tag, ulong seed)
    {
        Dump(trie, tag);
        var words = CollectWords(trie, u, "trie");
        var rng = new ProbeRng(seed);
        var range = u.size();
        RunProbes(trie, u, range, words, rng, TrieProbes);
        var nodes = trie.nodes_.Count;
        RunWalks(trie, range, rng, TrieWalks, r => r.Below(nodes));
        for (var id = 0; id < u.size(); ++id)
        {
            var vec = new List<int>();
            trie.unichar_id_to_patterns(id, u, vec);
            output.Append("C ").Append(Num(id)).Append(' ').Append(Ids(vec)).Append('\n');
            Cases++;
        }
    }

    // harness.cpp: RunTries. loadUnicharset returns a fresh copy of the model unicharset;
    // wordsPath and patternsPath are the files written by the native harness (null or empty
    // when the model has no dawg to take words from).
    internal static DawgProbe Tries(Func<UNICHARSET> loadUnicharset, string fixedWords, string fixedPatterns, string? wordsPath, string? patternsPath)
    {
        var probe = new DawgProbe();
        var baseSet = loadUnicharset();
        probe.output.Append("UNICHARSET size=").Append(Num(baseSet.size())).Append('\n');

        var haveWords = wordsPath != null && new FileInfo(wordsPath).Length > 0;
        var havePatterns = patternsPath != null && new FileInfo(patternsPath).Length > 0;

        for (var policy = 0; policy < 3; ++policy)
        {
            var trie = new Trie(DawgType.DAWG_TYPE_WORD, "fixed", PermuterType.USER_DAWG_PERM, baseSet.size(), 0);
            var ok = trie.read_and_add_word_list(fixedWords, baseSet, (Trie.RTLReversePolicy)policy);
            var tag = "fixed-words policy=" + Num(policy) + " ok=" + (ok ? "1" : "0");
            probe.RunTrie(trie, baseSet, tag, TrieSeed + (ulong)policy);
        }

        if (haveWords)
        {
            var trie = new Trie(DawgType.DAWG_TYPE_WORD, "corpus", PermuterType.USER_DAWG_PERM, baseSet.size(), 0);
            var ok = trie.read_and_add_word_list(wordsPath!, baseSet, Trie.RTLReversePolicy.RRP_REVERSE_IF_HAS_RTL);
            probe.RunTrie(trie, baseSet, "corpus-words ok=" + (ok ? "1" : "0"), TrieSeed + 10);
        }

        var runs = new List<(string Name, string Path, ulong Seed, bool Presized)>
        {
            ("fixed-patterns", fixedPatterns, TrieSeed + 20, false),
            ("fixed-patterns-sized", fixedPatterns, TrieSeed + 22, true)
        };
        if (havePatterns)
        {
            runs.Add(("corpus-patterns", patternsPath!, TrieSeed + 21, false));
            runs.Add(("corpus-patterns-sized", patternsPath!, TrieSeed + 23, true));
        }
        foreach (var run in runs)
        {
            var u = loadUnicharset();
            var trie = new Trie(DawgType.DAWG_TYPE_PATTERN, "pattern", PermuterType.USER_PATTERN_PERM,
                run.Presized ? u.size() + 6 : u.size(), 0);
            trie.initialize_patterns(u);
            // initialize_patterns raises unicharset_size_ after the edge masks were computed
            // from the smaller size (Dict::Load does the same). When the six pattern ids no
            // longer fit in the letter bits they overwrite the flag bits of the edges, and the
            // harness does not build the trie (see harness.cpp).
            if ((ulong)trie.unicharset_size_ > trie.letter_mask_)
            {
                probe.output.Append("PATTERNS-SKIPPED ").Append(run.Name).Append(" unicharset=").Append(Num(u.size())).Append('\n');
                continue;
            }
            var ok = trie.read_pattern_list(run.Path, u);
            var tag = run.Name + " ok=" + (ok ? "1" : "0") + " unicharset=" + Num(u.size());
            probe.RunTrie(trie, u, tag, run.Seed);
        }
        return probe;
    }
}
