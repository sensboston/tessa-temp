// Differential test for Dict (dict.cpp, context.cpp, hyphen.cpp, stopper.cpp) against the real upstream
// sources (tests/native/dict/harness.cpp).
//
// For each model (eng, deu, ara, hin, rus and chi_sim, fast and best) the harness loads the dictionary in
// up to three modes: lstm (Dict::LoadLSTM), lstmuser (LoadLSTM with a user words file and a user patterns
// file, which makes the pattern trie of the known initialize_patterns problem) and legacy (Dict::Load on a
// small traineddata made from the LSTM components). It then runs queries made with an LCG: walks of real
// and mutated words through def_letter_is_okay, valid_word, valid_punctuation, case_ok, the hyphen state,
// valid_bigram, the dawg accessors, the stopper tests, adjust_word, the document dictionary and
// ReplaceAmbig, and prints one line per query with the hash of a text that has every result and the state
// after it. This test repeats every mode on the port and must write the identical lines (the setup lines
// and the text of the first queries are compared too). The query code is mirrored from the harness: keep
// both files in step.
//
// TESS_DICT_EXPECTED names the harness output, TESS_DICT_REFERENCE the directory with the files that the
// harness made (user words, user patterns, legacy traineddata), TESS_CORPUS_DIR the corpus with the
// models. In CI a missing reference is a failure; locally the test returns quietly.
// TESS_DICT_FULL=1 (together with the harness variable DICT_FULL) compares the text of every query, for
// debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Dict;
using Xunit.Abstractions;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using DictClass = Tesseract.Dict.Dict;

namespace Tesseract.Tests.Dict;

public sealed class DictDifferentialTests
{
    private const int kFullQueries = 12;
    private const int kMaxWordLength = 40;

    private readonly ITestOutputHelper output;

    public DictDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private sealed class Rng
    {
        private ulong s;

        internal Rng(ulong seed)
        {
            s = seed;
        }

        internal uint Next()
        {
            unchecked
            {
                s = s * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(s >> 33);
        }

        internal uint Below(uint n)
        {
            return Next() % n;
        }

        internal uint Below(int n)
        {
            return Next() % (uint)n;
        }
    }

    private static string I(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string U(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Bits(float f)
    {
        return BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture);
    }

    private static string Hex(byte[] bytes)
    {
        var sb = new StringBuilder();
        foreach (var b in bytes)
        {
            sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    private static string Flag(bool value)
    {
        return value ? "1" : "0";
    }

    private static ulong Fnv(string text)
    {
        unchecked
        {
            ulong h = 14695981039346656037UL;
            foreach (var c in Encoding.UTF8.GetBytes(text))
            {
                h ^= c;
                h *= 1099511628211UL;
            }
            return h;
        }
    }

    // ---- dumps ----------------------------------------------------------------------------------

    private static string DumpPositions(DawgPositionVector v)
    {
        var t = new StringBuilder();
        t.Append('[').Append(I(v.Count)).Append(':');
        foreach (var p in v)
        {
            t.Append(" (").Append(I(p.dawg_index)).Append(',').Append(I(p.dawg_ref)).Append(',').Append(I(p.punc_index))
                .Append(',').Append(I(p.punc_ref)).Append(',').Append(p.back_to_punc ? "1" : "0").Append(')');
        }
        t.Append(']');
        return t.ToString();
    }

    private static string DumpIds(List<int> ids)
    {
        var t = new StringBuilder();
        foreach (var id in ids)
        {
            t.Append(I(id)).Append(',');
        }
        return t.ToString();
    }

    private static string DumpWord(string tag, WERD_CHOICE w)
    {
        var t = new StringBuilder();
        t.Append("W ").Append(tag).Append(" len=").Append(U(w.length())).Append(" ids=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(I(w.unichar_id(i))).Append(',');
        }
        t.Append(" st=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(U(w.state(i))).Append(',');
        }
        t.Append(" ce=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(Bits(w.certainty(i))).Append(',');
        }
        t.Append(" r=").Append(Bits(w.rating()));
        t.Append(" c=").Append(Bits(w.certainty()));
        t.Append(" f=").Append(Bits(w.adjust_factor()));
        t.Append(" p=").Append(I(w.permuter()));
        t.Append(" a=").Append(Flag(w.dangerous_ambig_found()));
        t.Append(" s=").Append(Hex(w.unichar_string()));
        t.Append('\n');
        return t.ToString();
    }

    // ---- the environment of a model -------------------------------------------------------------

    private sealed class Env
    {
        internal LstmParams Params = new LstmParams();
        internal UNICHARSET Unicharset = new UNICHARSET();
        internal TessdataManager Mgr = new TessdataManager();
        internal DictClass Dict = null!;
        internal string Lang = string.Empty;
        internal List<int> Digits = new List<int>();
        internal List<List<int>> PatternWords = new List<List<int>>();
        internal bool Legacy;
        internal int Query;

        internal int Size => Unicharset.size();
    }

    private static Dawg? PickDawg(Env e, Rng r)
    {
        int n = e.Dict.NumDawgs();
        if (n == 0)
        {
            return null;
        }
        Dawg? d = e.Dict.GetDawg((int)r.Below(n));
        if (d == null || d.type() == DawgType.DAWG_TYPE_PATTERN)
        {
            return null;
        }
        return d;
    }

    private static List<int> RandomWalk(Dawg dawg, Rng r)
    {
        var ids = new List<int>();
        long node = 0;
        var vec = new List<NodeChild>();
        for (int step = 0; step < kMaxWordLength; ++step)
        {
            vec.Clear();
            dawg.unichar_ids_of(node, vec, false);
            if (vec.Count == 0)
            {
                break;
            }
            NodeChild c = vec[(int)r.Below(vec.Count)];
            ids.Add(c.unichar_id);
            long next = dawg.next_node(c.edge_ref);
            if (dawg.end_of_word(c.edge_ref) && (next == 0 || r.Below(3) == 0))
            {
                break;
            }
            if (next == 0)
            {
                break;
            }
            node = next;
        }
        return ids;
    }

    private static int RandomId(Env e, Rng r)
    {
        return (int)r.Below(e.Size);
    }

    private static List<int> FillPlaceholder(Env e, Rng r, List<int> ids, bool digit)
    {
        var output = new List<int>();
        Dawg? core = null;
        if (!digit)
        {
            for (int i = 0; i < e.Dict.NumDawgs(); ++i)
            {
                Dawg? d = e.Dict.GetDawg(i);
                if (d != null && d.type() == DawgType.DAWG_TYPE_WORD)
                {
                    core = d;
                    break;
                }
            }
        }
        foreach (int id in ids)
        {
            if (id != Dawg.kPatternUnicharID)
            {
                output.Add(id);
            }
            else if (digit && e.Digits.Count != 0)
            {
                output.Add(e.Digits[(int)r.Below(e.Digits.Count)]);
            }
            else if (core != null)
            {
                output.AddRange(RandomWalk(core, r));
            }
            else
            {
                output.Add(RandomId(e, r));
            }
        }
        return output;
    }

    private static void Mutate(Env e, Rng r, List<int> ids)
    {
        int count = 1 + (int)r.Below(3);
        for (int m = 0; m < count; ++m)
        {
            uint op = r.Below(6);
            int n = ids.Count;
            if (op == 0 && n > 0)
            {
                int pos = (int)r.Below(n);
                int id = RandomId(e, r);
                ids[pos] = id;
            }
            else if (op == 1 && n < kMaxWordLength)
            {
                int pos = (int)r.Below(n + 1);
                int id = RandomId(e, r);
                ids.Insert(pos, id);
            }
            else if (op == 2 && n > 0)
            {
                ids.RemoveAt((int)r.Below(n));
            }
            else if (op == 3 && n > 1)
            {
                int i = (int)r.Below(n - 1);
                (ids[i], ids[i + 1]) = (ids[i + 1], ids[i]);
            }
            else if (op == 4 && n > 0)
            {
                int i = (int)r.Below(n);
                int id = ids[i];
                uint which = r.Below(2);
                int other = which == 0 ? e.Unicharset.to_upper(id) : e.Unicharset.to_lower(id);
                if (other >= 0 && other < e.Size)
                {
                    ids[i] = other;
                }
            }
            else if (op == 5 && n > 1)
            {
                int newSize = 1 + (int)r.Below(n - 1);
                ids.RemoveRange(newSize, ids.Count - newSize);
            }
        }
    }

    private static List<int> GenWord(Env e, Rng r)
    {
        var ids = new List<int>();
        uint kind = r.Below(10);
        if (kind <= 3)
        {
            Dawg? d = PickDawg(e, r);
            if (d != null)
            {
                ids = RandomWalk(d, r);
                if (d.type() == DawgType.DAWG_TYPE_PUNCTUATION)
                {
                    ids = FillPlaceholder(e, r, ids, false);
                }
                else if (d.type() == DawgType.DAWG_TYPE_NUMBER)
                {
                    ids = FillPlaceholder(e, r, ids, true);
                }
            }
        }
        else if (kind == 4)
        {
            for (int i = 0; i < e.Dict.NumDawgs(); ++i)
            {
                Dawg? d = e.Dict.GetDawg(i);
                if (d != null && d.type() == DawgType.DAWG_TYPE_PUNCTUATION)
                {
                    ids = FillPlaceholder(e, r, RandomWalk(d, r), false);
                    break;
                }
            }
        }
        else if (kind == 5)
        {
            for (int i = 0; i < e.Dict.NumDawgs(); ++i)
            {
                Dawg? d = e.Dict.GetDawg(i);
                if (d != null && d.type() == DawgType.DAWG_TYPE_NUMBER)
                {
                    ids = FillPlaceholder(e, r, RandomWalk(d, r), true);
                    break;
                }
            }
        }
        else if (kind == 6)
        {
            int n = 1 + (int)r.Below(8);
            for (int i = 0; i < n; ++i)
            {
                ids.Add(RandomId(e, r));
            }
        }
        else if (kind == 7)
        {
            if (e.PatternWords.Count != 0)
            {
                ids = new List<int>(e.PatternWords[(int)r.Below(e.PatternWords.Count)]);
            }
        }
        else if (kind == 8)
        {
            Dawg? d = PickDawg(e, r);
            if (d != null)
            {
                ids = RandomWalk(d, r);
                int hyphen = e.Unicharset.unichar_to_id("-");
                if (hyphen >= 0)
                {
                    ids.Add(hyphen);
                }
            }
        }
        else
        {
            Dawg? d = PickDawg(e, r);
            if (d != null)
            {
                ids = RandomWalk(d, r);
                List<int> second = RandomWalk(d, r);
                ids.AddRange(second);
            }
        }
        if (r.Below(3) == 0)
        {
            Mutate(e, r, ids);
        }
        if (ids.Count > kMaxWordLength)
        {
            ids.RemoveRange(kMaxWordLength, ids.Count - kMaxWordLength);
        }
        for (int i = 0; i < ids.Count; ++i)
        {
            if (ids[i] < 0 || ids[i] >= e.Size)
            {
                ids[i] = 0;
            }
        }
        return ids;
    }

    private static float RandRating(Rng r)
    {
        return (float)r.Below(1600) / 16.0f;
    }

    private static float RandCertainty(Rng r)
    {
        return -(float)r.Below(160) / 16.0f;
    }

    private static WERD_CHOICE MakeWord(Env e, Rng r, List<int> ids)
    {
        var w = new WERD_CHOICE(e.Unicharset);
        foreach (int id in ids)
        {
            int blobs = 1 + (int)r.Below(3);
            float rating = RandRating(r);
            float certainty = RandCertainty(r);
            w.append_unichar_id(id, blobs, rating, certainty);
        }
        w.set_permuter((byte)r.Below((int)PermuterType.NUM_PERMUTER_TYPES));
        return w;
    }

    // ---- queries --------------------------------------------------------------------------------

    private static string DumpHyphenState(Env e)
    {
        DictClass d = e.Dict;
        var t = new StringBuilder();
        t.Append("Y hy=").Append(Flag(d.hyphenated())).Append(" base=").Append(I(d.hyphen_base_size()))
            .Append(" last=").Append(Flag(d.last_word_on_line_)).Append(" active=");
        t.Append(DumpPositions(d.hyphen_active_dawgs_));
        if (d.hyphen_word_ != null)
        {
            t.Append('\n').Append(DumpWord("hy", d.hyphen_word_));
        }
        else
        {
            t.Append(" word=null\n");
        }
        return t.ToString();
    }

    private static string Walk(Env e, Rng r, List<int> ids, DawgPositionVector? lastUpdated, bool verbose)
    {
        DictClass d = e.Dict;
        var t = new StringBuilder();
        var av = new DawgPositionVector[] { new DawgPositionVector(), new DawgPositionVector() };
        bool suppress = r.Below(4) == 0;
        bool useInit = r.Below(2) == 0;
        if (useInit)
        {
            d.init_active_dawgs(av[0], suppress);
        }
        else
        {
            d.default_dawgs(av[0], suppress);
        }
        t.Append("walk n=").Append(I(ids.Count)).Append(" init=").Append(Flag(useInit)).Append(" sup=").Append(Flag(suppress))
            .Append(" ids=").Append(DumpIds(ids)).Append(" start=");
        t.Append(DumpPositions(av[0])).Append('\n');
        var args = new DawgArgs(av[0], av[1], PermuterType.NO_PERM);
        int last = ids.Count - 1;
        if (lastUpdated != null)
        {
            lastUpdated.Clear();
            lastUpdated.AddRange(av[0]);
        }
        for (int i = 0; i <= last; ++i)
        {
            bool wordEnd = r.Below(8) == 0 ? i != last : i == last;
            int perm = d.LetterIsOkay(args, e.Unicharset, ids[i], wordEnd);
            if (verbose)
            {
                t.Append("  step ").Append(I(i)).Append(" id=").Append(I(ids[i])).Append(" end=").Append(Flag(wordEnd))
                    .Append(" perm=").Append(I(perm)).Append(" ap=").Append(I((int)args.permuter)).Append(" ve=")
                    .Append(Flag(args.valid_end)).Append(" upd=");
                t.Append(DumpPositions(args.updated_dawgs)).Append('\n');
            }
            if (lastUpdated != null)
            {
                var copy = new DawgPositionVector();
                copy.AddRange(args.updated_dawgs);
                lastUpdated.Clear();
                lastUpdated.AddRange(copy);
            }
            if (ReferenceEquals(args.updated_dawgs, av[1]))
            {
                args.updated_dawgs = av[0];
                args.active_dawgs = av[1];
            }
            else
            {
                args.updated_dawgs = av[1];
                args.active_dawgs = av[0];
            }
            if (perm == (int)PermuterType.NO_PERM && r.Below(4) != 0)
            {
                break;
            }
        }
        t.Append("  end perm=").Append(I((int)args.permuter)).Append(" ve=").Append(Flag(args.valid_end)).Append('\n');
        return t.ToString();
    }

    private static string QueryWalk(Env e, Rng r)
    {
        List<int> ids = GenWord(e, r);
        return Walk(e, r, ids, null, true);
    }

    private static string QueryValidWord(Env e, Rng r)
    {
        DictClass d = e.Dict;
        List<int> ids = GenWord(e, r);
        WERD_CHOICE w = MakeWord(e, r, ids);
        var t = new StringBuilder();
        t.Append("validword ids=").Append(DumpIds(ids)).Append('\n');
        t.Append("  vw=").Append(I(d.valid_word(w, false))).Append(" vwn=").Append(I(d.valid_word(w, true)))
            .Append(" vw1=").Append(I(d.valid_word(w))).Append(" vwon=").Append(I(d.valid_word_or_number(w)))
            .Append(" vp=").Append(Flag(d.valid_punctuation(w))).Append(" co=").Append(I(d.case_ok(w)))
            .Append(" ag=").Append(Flag(d.absolute_garbage(w, e.Unicharset))).Append('\n');
        var text = new List<byte>();
        foreach (int id in ids)
        {
            if (id >= (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT)
            {
                text.AddRange(e.Unicharset.id_to_unichar(id));
            }
        }
        t.Append("  str=").Append(Hex(text.ToArray())).Append(" vws=").Append(I(d.valid_word(text.ToArray()))).Append('\n');
        t.Append(DumpWord("w", w));
        return t.ToString();
    }

    private static string QueryHyphen(Env e, Rng r)
    {
        DictClass d = e.Dict;
        var t = new StringBuilder("hyphen ");
        uint op = r.Below(4);
        if (op == 0)
        {
            bool last = r.Below(2) == 0;
            t.Append("reset last=").Append(Flag(last)).Append('\n');
            d.reset_hyphen_vars(last);
        }
        else if (op == 1)
        {
            List<int> ids = GenWord(e, r);
            int hyphen = e.Unicharset.unichar_to_id("-");
            if (hyphen >= 0 && r.Below(2) == 0)
            {
                ids.Add(hyphen);
            }
            if (ids.Count == 0)
            {
                ids.Add(RandomId(e, r));
            }
            WERD_CHOICE w = MakeWord(e, r, ids);
            bool tie = r.Below(4) == 0;
            if (tie && d.hyphen_word_ != null)
            {
                w.set_rating(d.hyphen_word_.rating());
            }
            var positions = new DawgPositionVector();
            t.Append("set\n").Append(Walk(e, r, ids, positions, false));
            t.Append(DumpWord("in", w));
            t.Append("  positions=").Append(DumpPositions(positions)).Append('\n');
            d.set_hyphen_word(w, positions);
        }
        else if (op == 2)
        {
            List<int> ids = GenWord(e, r);
            if (ids.Count == 0)
            {
                ids.Add(RandomId(e, r));
            }
            int hyphen = e.Unicharset.unichar_to_id("-");
            if (hyphen >= 0 && r.Below(2) == 0)
            {
                ids.Add(hyphen);
            }
            WERD_CHOICE w = MakeWord(e, r, ids);
            int id = ids[ids.Count - 1];
            t.Append("end ids=").Append(DumpIds(ids)).Append(" he=").Append(Flag(d.has_hyphen_end(w))).Append(" he0=")
                .Append(Flag(d.has_hyphen_end(e.Unicharset, id, false))).Append(" he1=")
                .Append(Flag(d.has_hyphen_end(e.Unicharset, id, true))).Append('\n');
        }
        else
        {
            List<int> ids = GenWord(e, r);
            WERD_CHOICE w = MakeWord(e, r, ids);
            _ = w;
            var copy = new WERD_CHOICE(e.Unicharset);
            int copyId = RandomId(e, r);
            copy.append_unichar_id(copyId, 1, 1.0f, -1.0f);
            d.copy_hyphen_info(copy);
            var av = new DawgPositionVector();
            bool ambigs = r.Below(2) == 0;
            d.init_active_dawgs(av, ambigs);
            t.Append("copy amb=").Append(Flag(ambigs)).Append('\n');
            t.Append(DumpWord("copy", copy));
            t.Append("  init=").Append(DumpPositions(av)).Append('\n');
        }
        t.Append(DumpHyphenState(e));
        return t.ToString();
    }

    private static string QueryBigram(Env e, Rng r)
    {
        DictClass d = e.Dict;
        List<int> a = GenWord(e, r);
        List<int> b = GenWord(e, r);
        WERD_CHOICE w1 = MakeWord(e, r, a);
        WERD_CHOICE w2 = MakeWord(e, r, b);
        var t = new StringBuilder();
        t.Append("bigram a=").Append(DumpIds(a)).Append(" b=").Append(DumpIds(b)).Append(" vb=")
            .Append(Flag(d.valid_bigram(w1, w2))).Append(" vb21=").Append(Flag(d.valid_bigram(w2, w1))).Append('\n');
        return t.ToString();
    }

    private static string QueryMisc(Env e, Rng r)
    {
        DictClass d = e.Dict;
        int id = RandomId(e, r);
        var t = new StringBuilder();
        t.Append("misc id=").Append(I(id)).Append(" cm=").Append(Flag(d.compound_marker(id))).Append(" ap=")
            .Append(Flag(d.is_apostrophe(id))).Append(" sd=").Append(Flag(d.IsSpaceDelimitedLang())).Append(" nd=")
            .Append(I(d.NumDawgs())).Append('\n');
        for (int i = 0; i < d.NumDawgs(); ++i)
        {
            Dawg? dawg = d.GetDawg(i);
            if (dawg == null)
            {
                t.Append("  dawg ").Append(I(i)).Append(" null\n");
                continue;
            }
            var vec = new List<NodeChild>();
            dawg.unichar_ids_of(0, vec, false);
            long edge = vec.Count == 0 ? Dawg.NO_EDGE : vec[(int)r.Below(vec.Count)].edge_ref;
            long start = DictClass.GetStartingNode(dawg, edge);
            t.Append("  dawg ").Append(I(i)).Append(" type=").Append(I((int)dawg.type())).Append(" perm=")
                .Append(I((int)dawg.permuter())).Append(" cfd=").Append(I(d.char_for_dawg(e.Unicharset, id, dawg)))
                .Append(" start=").Append(I(start)).Append(" pe=")
                .Append(I(dawg.edge_char_of(0, Dawg.kPatternUnicharID, true))).Append(" pu=")
                .Append(Flag(ReferenceEquals(d.GetPuncDawg(), dawg))).Append(" un=")
                .Append(Flag(ReferenceEquals(d.GetUnambigDawg(), dawg))).Append('\n');
        }
        t.Append("  vwp=");
        for (int p = 0; p < (int)PermuterType.NUM_PERMUTER_TYPES; ++p)
        {
            t.Append(Flag(DictClass.valid_word_permuter((byte)p, false))).Append(Flag(DictClass.valid_word_permuter((byte)p, true)))
                .Append(',');
        }
        t.Append('\n');
        return t.ToString();
    }

    private static string QueryStopper(Env e, Rng r)
    {
        DictClass d = e.Dict;
        List<int> ids = GenWord(e, r);
        WERD_CHOICE w = MakeWord(e, r, ids);
        if (r.Below(3) == 0)
        {
            w.set_dangerous_ambig_found_(true);
        }
        uint pass = r.Below(3);
        if (pass == 0)
        {
            d.SetupStopperPass1();
        }
        else if (pass == 1)
        {
            d.SetupStopperPass2();
        }
        bool noChoices = r.Below(10) == 0;
        d.stopper_no_acceptable_choices.SetValue(noChoices);
        var xh = (XHeightConsistencyEnum)r.Below(3);
        var t = new StringBuilder();
        t.Append("stopper pass=").Append(U(pass)).Append(" noacc=").Append(Flag(noChoices)).Append(" xh=")
            .Append(I((int)xh)).Append(" ids=").Append(DumpIds(ids)).Append('\n');
        t.Append(DumpWord("w", w));
        t.Append("  ac=").Append(Flag(d.AcceptableChoice(w, xh))).Append(" lsar=").Append(I(d.LengthOfShortestAlphaRun(w)))
            .Append(" uc=").Append(I(d.UniformCertainties(w))).Append('\n');
        // AcceptableResult through the best choice and the number of best choices.
        int count = 1 + (int)r.Below(2);
        bool isNull = r.Below(8) == 0;
        bool result = d.AcceptableResult(isNull ? null : w, count == 1);
        t.Append("  ar=").Append(Flag(result)).Append(" count=").Append(I(count)).Append(" null=").Append(Flag(isNull)).Append('\n');
        // adjust_word on a copy.
        bool nonword = r.Below(2) == 0;
        bool modify = r.Below(2) == 0;
        float additional = (float)r.Below(8) / 16.0f;
        var xh2 = (XHeightConsistencyEnum)r.Below(3);
        var adjusted = new WERD_CHOICE(w);
        d.adjust_word(adjusted, nonword, xh2, additional, modify, false);
        t.Append("  adjust nonword=").Append(Flag(nonword)).Append(" modify=").Append(Flag(modify)).Append(" add=")
            .Append(Bits(additional)).Append(" xh=").Append(I((int)xh2)).Append('\n');
        t.Append(DumpWord("adj", adjusted));
        return t.ToString();
    }

    private static string QueryDoc(Env e, Rng r)
    {
        DictClass d = e.Dict;
        if (!e.Legacy)
        {
            return "doc skipped\n";
        }
        List<int> ids = GenWord(e, r);
        WERD_CHOICE w = MakeWord(e, r, ids);
        var t = new StringBuilder();
        t.Append("doc ids=").Append(DumpIds(ids)).Append('\n');
        bool lowThreshold = r.Below(2) == 0;
        d.doc_dict_pending_threshold.SetValue(lowThreshold ? -20.0 : 0.0);
        uint op = r.Below(10);
        if (op == 0)
        {
            d.ResetDocumentDictionary();
            t.Append("  reset\n");
        }
        else
        {
            // Repeat the word so that pending words reach the document dictionary.
            int times = 1 + (int)r.Below(3);
            for (int i = 0; i < times; ++i)
            {
                d.add_document_word(w);
            }
            t.Append("  added ").Append(I(times)).Append('\n');
        }
        t.Append("  vw=").Append(I(d.valid_word(w))).Append('\n');
        t.Append(DumpWord("w", w));
        return t.ToString();
    }

    private static string DumpCell(MATRIX m, int col, int row)
    {
        BLOB_CHOICE_LIST? list = m[col, row];
        if (list == null)
        {
            return "  cell " + I(col) + "," + I(row) + " null\n";
        }
        var t = new StringBuilder();
        t.Append("  cell ").Append(I(col)).Append(',').Append(I(row)).Append(" n=").Append(I(list.Length())).Append(':');
        var it = new BLOB_CHOICE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            BLOB_CHOICE c = it.Data();
            MATRIX_COORD cell = c.matrix_cell();
            t.Append(" [u=").Append(I(c.unichar_id())).Append(" r=").Append(Bits(c.rating())).Append(" c=")
                .Append(Bits(c.certainty())).Append(" k=").Append(I((int)c.classifier())).Append(" m=").Append(I(cell.col))
                .Append(',').Append(I(cell.row)).Append(']');
        }
        t.Append('\n');
        return t.ToString();
    }

    private static string QueryReplaceAmbig(Env e, Rng r)
    {
        DictClass d = e.Dict;
        List<int> ids = GenWord(e, r);
        if (ids.Count > 6)
        {
            ids.RemoveRange(6, ids.Count - 6);
        }
        if (ids.Count < 2)
        {
            while (ids.Count < 2)
            {
                ids.Add(RandomId(e, r));
            }
        }
        var t = new StringBuilder();
        t.Append("replace ids=").Append(DumpIds(ids)).Append('\n');
        var w = new WERD_CHOICE(e.Unicharset);
        int total = 0;
        var states = new List<int>();
        foreach (int id in ids)
        {
            int blobs = 1 + (int)r.Below(3);
            states.Add(blobs);
            total += blobs;
            float rating = RandRating(r);
            float certainty = RandCertainty(r);
            w.append_unichar_id(id, blobs, rating, certainty);
        }
        int bandwidth = 1 + (int)r.Below(3);
        var m = new MATRIX(total, bandwidth);
        int col = 0;
        for (int i = 0; i < ids.Count; ++i)
        {
            int row = col + states[i] - 1;
            if (row - col + 1 > m.bandwidth())
            {
                m.IncreaseBandSize(row - col + 1);
            }
            var list = new BLOB_CHOICE_LIST();
            var it = new BLOB_CHOICE_IT(list);
            float rating = RandRating(r);
            float certainty = RandCertainty(r);
            var c = new BLOB_CHOICE(ids[i], rating, certainty, 3, 0.5f, 1.5f, 0.25f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
            c.set_matrix_cell(col, row);
            it.AddToEnd(c);
            if (r.Below(3) == 0)
            {
                int otherId = RandomId(e, r);
                float otherRating = RandRating(r);
                float otherCertainty = RandCertainty(r);
                it.AddToEnd(new BLOB_CHOICE(otherId, otherRating, otherCertainty, 3, 0.5f, 1.5f, 0.25f,
                    BlobChoiceClassifier.BCC_ADAPTED_CLASSIFIER));
            }
            m[col, row] = list;
            col += states[i];
        }
        int n = ids.Count;
        int size = 1 + (int)r.Below(Math.Min(n, 3));
        int begin = (int)r.Below(n - size + 1);
        int correct = RandomId(e, r);
        if (r.Below(4) == 0)
        {
            // The correct ngram may already have a choice in the cell it will go to.
            correct = ids[begin];
        }
        t.Append(DumpWord("before", w));
        t.Append("  begin=").Append(I(begin)).Append(" size=").Append(I(size)).Append(" correct=").Append(I(correct))
            .Append(" bw=").Append(I(bandwidth)).Append('\n');
        d.ReplaceAmbig(begin, size, correct, w, m);
        t.Append(DumpWord("after", w));
        t.Append("  dim=").Append(I(m.dimension())).Append(" bw=").Append(I(m.bandwidth())).Append('\n');
        for (int c2 = 0; c2 < m.dimension(); ++c2)
        {
            for (int rw = c2; rw < Math.Min(m.dimension(), c2 + m.bandwidth()); ++rw)
            {
                t.Append(DumpCell(m, c2, rw));
            }
        }
        return t.ToString();
    }

    // ---- model loading --------------------------------------------------------------------------

    // A unicharset with Latin letters, digits and punctuation and then filler unichars up to the given size
    // (see the harness).
    private static void BuildSynthetic(UNICHARSET u, int total)
    {
        var chars = new List<string>();
        for (char c = 'a'; c <= 'z'; ++c)
        {
            chars.Add(c.ToString());
        }
        for (char c = 'A'; c <= 'Z'; ++c)
        {
            chars.Add(c.ToString());
        }
        for (char c = '0'; c <= '9'; ++c)
        {
            chars.Add(c.ToString());
        }
        foreach (string p in new[] { ".", ",", "-", "\\", "*", "?", "'", "/", "(", ")", ":" })
        {
            chars.Add(p);
        }
        foreach (string c in chars)
        {
            u.unichar_insert(c);
        }
        int filler = 0;
        while (u.size() < total)
        {
            uint cp = 0x4E00u + (uint)filler++;
            var utf8 = new byte[] { (byte)(0xE0 | (cp >> 12)), (byte)(0x80 | ((cp >> 6) & 0x3F)), (byte)(0x80 | (cp & 0x3F)) };
            u.unichar_insert(utf8);
        }
        for (int i = 0; i < chars.Count; ++i)
        {
            int id = u.unichar_to_id(chars[i]);
            char c = chars[i][0];
            if (i < 52)
            {
                u.set_isalpha(id, true);
                u.set_script(id, "Latin");
                if (c >= 'a' && c <= 'z')
                {
                    u.set_islower(id, true);
                    u.set_other_case(id, u.unichar_to_id(((char)(c - 'a' + 'A')).ToString()));
                }
                else
                {
                    u.set_isupper(id, true);
                    u.set_other_case(id, u.unichar_to_id(((char)(c - 'A' + 'a')).ToString()));
                }
            }
            else if (i < 62)
            {
                u.set_isdigit(id, true);
                u.set_script(id, "Common");
            }
            else
            {
                u.set_ispunctuation(id, true);
                u.set_script(id, "Common");
            }
        }
        for (int id = u.unichar_to_id("a") + 0; id < u.size(); ++id)
        {
            if (id >= (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT + chars.Count)
            {
                u.set_isalpha(id, true);
                u.set_script(id, "Common");
            }
        }
        u.post_load_setup();
    }

    private static string LangOf(string path)
    {
        string baseName = Path.GetFileName(path);
        int dot = baseName.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? baseName : baseName.Substring(0, dot);
    }

    private static bool LoadUnicharset(Env e, TessdataType type)
    {
        var file = new TFile();
        if (!e.Mgr.GetComponent(type, file))
        {
            return false;
        }
        return e.Unicharset.load_from_file(file, false);
    }

    private static string DumpTrie(Trie t)
    {
        var o = new StringBuilder();
        o.Append("  trie nodes=").Append(I(t.nodes_.Count)).Append(" edges=").Append(t.num_edges_.ToString(CultureInfo.InvariantCulture))
            .Append(" usize=").Append(I(t.unicharset_size_)).Append(" fsb=").Append(I(t.flag_start_bit_)).Append(" nsb=")
            .Append(I(t.next_node_start_bit_)).Append(" lmask=").Append(t.letter_mask_.ToString("x16", CultureInfo.InvariantCulture))
            .Append(" nmask=").Append(t.next_node_mask_.ToString("x16", CultureInfo.InvariantCulture)).Append(" fmask=")
            .Append(t.flags_mask_.ToString("x16", CultureInfo.InvariantCulture)).Append('\n');
        o.Append("  patterns a=").Append(I(t.alpha_pattern_)).Append(" d=").Append(I(t.digit_pattern_)).Append(" n=")
            .Append(I(t.alphanum_pattern_)).Append(" p=").Append(I(t.punc_pattern_)).Append(" l=").Append(I(t.lower_pattern_))
            .Append(" u=").Append(I(t.upper_pattern_)).Append(" init=").Append(Flag(t.initialized_patterns_)).Append('\n');
        o.Append("  overflow:");
        int[] ids = { t.alpha_pattern_, t.digit_pattern_, t.alphanum_pattern_, t.punc_pattern_, t.lower_pattern_, t.upper_pattern_ };
        foreach (int id in ids)
        {
            o.Append(' ').Append(I(id)).Append(':').Append(((ulong)(long)id & ~t.letter_mask_) != 0 ? "1" : "0");
        }
        o.Append('\n');
        unchecked
        {
            ulong h = 14695981039346656037UL;
            for (int n = 0; n < t.nodes_.Count; ++n)
            {
                for (int dir = 0; dir < 2; ++dir)
                {
                    List<ulong> edges = dir == 0 ? t.nodes_[n].forward_edges : t.nodes_[n].backward_edges;
                    h = (h ^ (ulong)(edges.Count + 1000 * dir)) * 1099511628211UL;
                    foreach (ulong edge in edges)
                    {
                        h = (h ^ edge) * 1099511628211UL;
                    }
                }
            }
            o.Append("  edgehash=").Append(h.ToString("x16", CultureInfo.InvariantCulture)).Append('\n');
            int maxEdges = 0;
            for (int n = 0; n < t.nodes_.Count; ++n)
            {
                maxEdges = Math.Max(maxEdges, t.nodes_[n].forward_edges.Count);
            }
            o.Append("  maxedges=").Append(I(maxEdges)).Append(" limit=")
                .Append((t.letter_mask_ + 1).ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
        int limit = Math.Min(t.nodes_.Count, 40);
        for (int n = 0; n < limit; ++n)
        {
            o.Append("  node ").Append(I(n)).Append(" F:");
            int shown = 0;
            foreach (ulong edge in t.nodes_[n].forward_edges)
            {
                if (shown++ >= 12)
                {
                    break;
                }
                o.Append(' ').Append(edge.ToString("x", CultureInfo.InvariantCulture));
            }
            o.Append('\n');
        }
        return o.ToString();
    }

    private static void PrintSetup(Env e, string mode, List<string> lines)
    {
        DictClass d = e.Dict;
        lines.Add("U " + I(e.Size) + " mode=" + mode + " lang=" + e.Lang);
        for (int i = 0; i < d.NumDawgs(); ++i)
        {
            Dawg? dawg = d.GetDawg(i);
            if (dawg == null)
            {
                lines.Add("D " + I(i) + " null");
                continue;
            }
            var line = new StringBuilder();
            line.Append("D ").Append(I(i)).Append(" type=").Append(I((int)dawg.type())).Append(" perm=")
                .Append(I((int)dawg.permuter())).Append(" lang=").Append(dawg.lang()).Append(" succ=");
            foreach (int s in d.successors_[i])
            {
                line.Append(I(s)).Append(',');
            }
            lines.Add(line.ToString());
            if (dawg.type() == DawgType.DAWG_TYPE_PATTERN)
            {
                string text = DumpTrie((Trie)dawg);
                foreach (string part in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    lines.Add(part);
                }
            }
        }
        var escapes = new StringBuilder("E");
        foreach (string c in new[] { "\\", "*", "c", "d", "n", "p", "a", "A" })
        {
            escapes.Append(' ').Append(I(e.Unicharset.unichar_to_id(c)));
        }
        lines.Add(escapes.ToString());
        lines.Add("B bigram=" + Flag(d.bigram_dawg_ != null) + " freq=" + Flag(d.freq_dawg_ != null) + " unambig=" +
                  Flag(d.unambig_dawg_ != null) + " punc=" + Flag(d.punc_dawg_ != null) + " doc=" +
                  Flag(d.document_words_ != null) + " pending=" + Flag(d.pending_words_ != null));
    }

    private static void ReadPatternWords(string path, Env e)
    {
        foreach (string line in File.ReadAllLines(path))
        {
            var ids = new List<int>();
            int p = 0;
            while (p < line.Length)
            {
                int comma = line.IndexOf(',', p);
                if (comma < 0)
                {
                    break;
                }
                ids.Add(int.Parse(line.AsSpan(p, comma - p), NumberStyles.Integer, CultureInfo.InvariantCulture));
                p = comma + 1;
            }
            if (ids.Count != 0)
            {
                e.PatternWords.Add(ids);
            }
        }
    }

    // Runs one model and mode. Returns the lines that the harness prints.
    private static List<string> RunQueries(string model, ulong seed, int queries, string mode, string prefix, bool full)
    {
        var lines = new List<string>();
        var e = new Env();
        e.Lang = LangOf(model);
        string traineddata = model;
        if (mode == "legacy")
        {
            traineddata = prefix + ".legacy.traineddata";
            e.Legacy = true;
        }
        if (model.StartsWith("synthetic:", StringComparison.Ordinal))
        {
            e.Lang = "syn";
            BuildSynthetic(e.Unicharset, int.Parse(model.AsSpan(10), NumberStyles.Integer, CultureInfo.InvariantCulture));
        }
        else
        {
            Assert.True(e.Mgr.Init(traineddata), "cannot read " + traineddata);
            Assert.True(LoadUnicharset(e, e.Legacy ? TessdataType.TESSDATA_UNICHARSET : TessdataType.TESSDATA_LSTM_UNICHARSET),
                "cannot load the unicharset of " + traineddata);
        }
        int sizeBefore = e.Size;
        e.Dict = new DictClass(e.Unicharset, e.Params.MemberParams, e.Lang);
        if (mode == "lstmuser")
        {
            e.Dict.user_words_file.Value = prefix + ".userwords.txt";
            e.Dict.user_patterns_file.Value = prefix + ".userpatterns.txt";
            ReadPatternWords(prefix + ".patwords.txt", e);
        }
        e.Dict.SetupForLoad(null);
        if (e.Legacy)
        {
            e.Dict.Load(e.Lang, e.Mgr);
        }
        else
        {
            e.Dict.LoadLSTM(e.Lang, e.Mgr);
        }
        Assert.True(e.Dict.FinishLoad(), "no dictionaries in " + traineddata);
        for (int id = 0; id < e.Size; ++id)
        {
            if (e.Unicharset.get_isdigit(id))
            {
                e.Digits.Add(id);
            }
        }
        lines.Add("MODE " + mode + " size_before=" + I(sizeBefore));
        PrintSetup(e, mode, lines);
        try
        {
        for (int q = 0; q < queries; ++q)
        {
            var r = new Rng(seed + (ulong)q * 1000003UL);
            uint pick = r.Below(100);
            uint kind;
            string text;
            e.Query = q;
            if (pick < 35)
            {
                kind = 0;
                text = QueryWalk(e, r);
            }
            else if (pick < 55)
            {
                kind = 1;
                text = QueryValidWord(e, r);
            }
            else if (pick < 67)
            {
                kind = 2;
                text = QueryHyphen(e, r);
            }
            else if (pick < 72)
            {
                kind = 3;
                text = QueryBigram(e, r);
            }
            else if (pick < 80)
            {
                kind = 4;
                text = QueryMisc(e, r);
            }
            else if (pick < 92)
            {
                kind = 5;
                text = QueryStopper(e, r);
            }
            else if (pick < 96)
            {
                kind = 6;
                text = QueryDoc(e, r);
            }
            else
            {
                kind = 7;
                text = QueryReplaceAmbig(e, r);
            }
            text += DumpHyphenState(e);
            lines.Add("H " + I(q) + " " + U(kind) + " " + Fnv(text).ToString("x16", CultureInfo.InvariantCulture));
            if (full || q < kFullQueries)
            {
                foreach (string part in text.Split('\n'))
                {
                    lines.Add(part);
                }
                lines.RemoveAt(lines.Count - 1); // the text ends with a newline: the last part is empty
            }
        }
        }
        catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
        {
            throw new InvalidOperationException(mode + " " + model + ": query " + e.Query + " failed: " + ex.Message, ex);
        }
        lines.Add("END");
        e.Dict.Dispose();
        return lines;
    }

    // ---- the test -------------------------------------------------------------------------------

    [Fact]
    public void DictionaryMatchesTheNativeReference()
    {
        string expectedPath = Environment.GetEnvironmentVariable("TESS_DICT_EXPECTED") ?? string.Empty;
        string referenceDir = Environment.GetEnvironmentVariable("TESS_DICT_REFERENCE") ?? string.Empty;
        string corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(expectedPath) || string.IsNullOrWhiteSpace(referenceDir) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_DICT_EXPECTED, TESS_DICT_REFERENCE and TESS_CORPUS_DIR are required in CI.");
            }
            output.WriteLine("The dictionary reference is not available; the differential test is skipped locally.");
            return;
        }
        Assert.True(File.Exists(expectedPath), "Missing reference file: " + expectedPath);
        bool full = Environment.GetEnvironmentVariable("TESS_DICT_FULL") == "1";
        string[] expected = File.ReadAllLines(expectedPath, new UTF8Encoding(false));
        int line = 0;
        int sections = 0;
        long queriesTotal = 0;
        int overflowSections = 0;
        while (line < expected.Length && expected[line] != "FINISHED")
        {
            string[] header = expected[line].Split(' ');
            Assert.True(header.Length == 6 && header[0] == "SECTION", "Bad section header at line " + (line + 1) + ": " + expected[line]);
            string modelRel = header[1];
            ulong seed = ulong.Parse(header[2], CultureInfo.InvariantCulture);
            int queries = int.Parse(header[3], CultureInfo.InvariantCulture);
            string mode = header[4];
            string tag = header[5];
            ++line;
            int end = line;
            while (end < expected.Length && expected[end] != "END")
            {
                ++end;
            }
            Assert.True(end < expected.Length, "Missing END in the section of " + modelRel + " " + mode);
            string model = modelRel.StartsWith("synthetic:", StringComparison.Ordinal)
                ? modelRel
                : Path.Combine(corpus, "models", modelRel.Replace('/', Path.DirectorySeparatorChar));
            string prefix = Path.Combine(referenceDir, tag);
            List<string> actual = RunQueries(model, seed, queries, mode, prefix, full);
            int expectedCount = end - line + 1;
            int n = Math.Min(actual.Count, expectedCount);
            for (int i = 0; i < n; ++i)
            {
                if (!string.Equals(actual[i], expected[line + i], StringComparison.Ordinal))
                {
                    var context = new StringBuilder();
                    for (int k = Math.Max(0, i - 3); k <= Math.Min(n - 1, i + 1); ++k)
                    {
                        context.Append("\n  expected: ").Append(expected[line + k]);
                        context.Append("\n  actual:   ").Append(actual[k]);
                    }
                    Assert.Fail(modelRel + " " + mode + ": first difference at output line " + (i + 1) + ":" + context);
                }
            }
            Assert.True(actual.Count == expectedCount,
                modelRel + " " + mode + ": " + actual.Count + " lines, expected " + expectedCount);
            for (int k = line; k < end; ++k)
            {
                if (expected[k].StartsWith("  overflow:", StringComparison.Ordinal) && expected[k].Contains(":1", StringComparison.Ordinal))
                {
                    ++overflowSections;
                }
            }
            queriesTotal += queries;
            ++sections;
            line = end + 1;
        }
        Assert.True(sections >= 42, "Too few sections in the reference: " + sections);
        // hin and rus (fast and best) and the four synthetic unicharsets near a power of two make a pattern
        // trie whose class ids do not fit in the letter bits; the test is empty without them.
        Assert.True(overflowSections >= 8, "Too few pattern tries with overflowing class ids: " + overflowSections);
        output.WriteLine("Compared " + sections + " sections, " + queriesTotal + " queries.");
    }
}
