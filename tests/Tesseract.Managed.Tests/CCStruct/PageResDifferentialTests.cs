// Differential test for page results (PAGE_RES, BLOCK_RES, ROW_RES, WERD_RES, PAGE_RES_IT, BoxWord,
// REJ, REJMAP, SEAM, SPLIT, BlamerBundle) against the real upstream pageres.cpp, boxword.cpp,
// rejctmap.cpp, seam.cpp, split.cpp and blamer.cpp (tests/native/pageres/harness.cpp).
//
// The harness reads the synthetic page images of the werd harness and the binarized corpus pages, runs
// block_edges, builds C_BLOBs, words, rows and blocks, a PAGE_RES with and without merge_similar_words,
// walks it with every PAGE_RES_IT movement, sets every word up for recognition with the LSTM unicharsets
// of the eng and ara models, makes synthetic recognition results with an LCG (ratings matrix, WERD_CHOICEs
// with random states) and applies the operations of the ported files, dumping every structure after each
// operation (floats by bits) in sections "S name count hash" (a long section is shortened to its first 12
// and last 4 lines, the hash covers all of them). After the images the standalone cases run (REJ and
// REJMAP, BoxWord, BlamerBundle). This test repeats every step on the port and must write the identical
// lines. The scenario code is mirrored from the harness: keep both files in step. Where the harness
// draws several random numbers, the draws are made in separate statements, in the order written here.
//
// TESS_PAGERES_EXPECTED names the harness output, TESS_WERD_REFERENCE the directory with the synthetic
// images, TESS_BINARIZE_REFERENCE the binarized corpus pages, TESS_CORPUS_DIR the corpus with the models.
// In CI a missing reference is a failure; locally the test is skipped. TESS_PAGERES_FULL=1 (together with
// the harness variable PAGERES_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using BLOCK_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK_RES>.Iterator;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using PARA_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.PARA>.Iterator;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using ROW_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW_RES>.Iterator;
using WERD_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_CHOICE>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;
using WERD_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>;
using WERD_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_RES>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed partial class PageResDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kMaxBlobs = 700;      // blobs used per image
    private const int kMaxSetupWords = 120; // words that get SetupForRecognition
    private const int kMaxHeavyWords = 14;  // words that get the copies, mergers and seams

    private readonly ITestOutputHelper output;

    public PageResDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private static bool full;

    private struct Rng
    {
        public ulong state;

        public uint Next()
        {
            unchecked
            {
                state = state * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(state >> 33);
        }

        public int Ri(int n) => (int)(Next() % (uint)n);

        public int Range(int lo, int hi) => lo + Ri(hi - lo + 1);
    }

    private static void Mix(ref ulong h, long v)
    {
        unchecked
        {
            h ^= (ulong)v;
            h *= 1099511628211UL;
        }
    }

    private static uint FBits(float f) => BitConverter.SingleToUInt32Bits(f);

    private static void Mixf(ref ulong h, float f) => Mix(ref h, FBits(f));

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private static string Hex32(uint v) => v.ToString("x8", CultureInfo.InvariantCulture);

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string B(bool v) => v ? "1" : "0";

    private static string F(float f) => Hex32(FBits(f));

    private static string HexBytes(byte[] s)
    {
        StringBuilder r = new StringBuilder();
        foreach (byte c in s)
        {
            r.Append(c.ToString("x2", CultureInfo.InvariantCulture));
        }
        return r.ToString();
    }

    // A string with one char per byte (the debug strings of the blamer) as bytes.
    private static byte[] Latin1(string s) => Encoding.Latin1.GetBytes(s);

    private static ulong HashLines(List<string> lines)
    {
        ulong h = kBasis;
        foreach (string s in lines)
        {
            foreach (char c in s)
            {
                Mix(ref h, (byte)c);
            }
            Mix(ref h, 10);
        }
        return h;
    }

    private static ulong HashStr(string s)
    {
        ulong h = kBasis;
        foreach (char c in s)
        {
            Mix(ref h, (byte)c);
        }
        return h;
    }

    // A section: header with the count and the hash, then the lines (all, or the first 12 and last 4).
    private static void Emit(List<string> output, string name, List<string> lines)
    {
        output.Add("S " + name + " " + N(lines.Count) + " " + Hex64(HashLines(lines)));
        if (full || lines.Count <= 40)
        {
            output.AddRange(lines);
        }
        else
        {
            for (int i = 0; i < 12; ++i)
            {
                output.Add(lines[i]);
            }
            for (int i = lines.Count - 4; i < lines.Count; ++i)
            {
                output.Add(lines[i]);
            }
        }
    }

    // The sections of a run, in the order of their first use.
    private sealed class Sections
    {
        private readonly List<KeyValuePair<string, List<string>>> list = new List<KeyValuePair<string, List<string>>>();

        public List<string> this[string name]
        {
            get
            {
                foreach (KeyValuePair<string, List<string>> p in list)
                {
                    if (p.Key == name)
                    {
                        return p.Value;
                    }
                }
                List<string> created = new List<string>();
                list.Add(new KeyValuePair<string, List<string>>(name, created));
                return created;
            }
            set
            {
                List<string> target = this[name];
                target.Clear();
                target.AddRange(value);
            }
        }

        public void Write(List<string> output)
        {
            foreach (KeyValuePair<string, List<string>> p in list)
            {
                Emit(output, p.Key, p.Value);
            }
            list.Clear();
        }
    }

    // ---- dump helpers ---------------------------------------------------------------------------

    private static string BoxText(TBOX b) =>
        N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());

    private static void MixBox(ref ulong h, TBOX b)
    {
        Mix(ref h, b.left());
        Mix(ref h, b.bottom());
        Mix(ref h, b.right());
        Mix(ref h, b.top());
    }

    private static void MixEdgept(ref ulong h, EDGEPT p)
    {
        Mix(ref h, p.pos.x);
        Mix(ref h, p.pos.y);
        Mix(ref h, p.vec.x);
        Mix(ref h, p.vec.y);
        Mix(ref h, p.is_hidden ? 1 : 0);
        Mix(ref h, p.runlength);
        Mix(ref h, p.dir);
        Mix(ref h, p.@fixed ? 1 : 0);
        Mix(ref h, p.start_step);
        Mix(ref h, p.step_count);
        Mix(ref h, p.src_outline != null ? 1 : 0);
    }

    private static ulong TesslineHash(TESSLINE o)
    {
        ulong h = kBasis;
        Mix(ref h, o.topleft.x);
        Mix(ref h, o.topleft.y);
        Mix(ref h, o.botright.x);
        Mix(ref h, o.botright.y);
        Mix(ref h, o.start.x);
        Mix(ref h, o.start.y);
        Mix(ref h, o.is_hole ? 1 : 0);
        int n = 0;
        if (o.loop != null)
        {
            EDGEPT p = o.loop;
            do
            {
                MixEdgept(ref h, p);
                p = p.next!;
                ++n;
            } while (p != o.loop && n < 100000);
        }
        Mix(ref h, n);
        return h;
    }

    private static ulong TblobHash(TBLOB b)
    {
        ulong h = kBasis;
        int n = 0;
        for (TESSLINE? o = b.outlines; o != null && n < 100000; o = o.next)
        {
            Mix(ref h, unchecked((long)TesslineHash(o)));
            ++n;
        }
        Mix(ref h, n);
        MixBox(ref h, b.bounding_box());
        return h;
    }

    private static readonly int[][] kProbePoints =
    {
        new[] { 0, 0 }, new[] { 10, 20 }, new[] { -5, 7 }, new[] { 100, 100 }, new[] { 300, -40 }, new[] { 7, 64 },
    };

    private static ulong DenormHash(DENORM d)
    {
        ulong h = kBasis;
        Mixf(ref h, d.x_origin_);
        Mixf(ref h, d.y_origin_);
        Mixf(ref h, d.x_scale_);
        Mixf(ref h, d.y_scale_);
        Mixf(ref h, d.final_xshift_);
        Mixf(ref h, d.final_yshift_);
        Mix(ref h, d.inverse() ? 1 : 0);
        Mix(ref h, d.rotation_.HasValue ? 1 : 0);
        if (d.rotation_.HasValue)
        {
            Mixf(ref h, d.rotation_.Value.x());
            Mixf(ref h, d.rotation_.Value.y());
        }
        Mix(ref h, d.x_map_ != null ? 1 : 0);
        Mix(ref h, d.y_map_ != null ? 1 : 0);
        Mix(ref h, d.block_ != null ? 1 : 0);
        int depth = 0;
        for (DENORM? p = d.predecessor_; p != null && depth < 50; p = p.predecessor_)
        {
            ++depth;
        }
        Mix(ref h, depth);
        foreach (int[] p in kProbePoints)
        {
            TPOINT tin = new TPOINT((short)p[0], (short)p[1]);
            d.NormTransform(null, tin, out TPOINT tout);
            Mix(ref h, tout.x);
            Mix(ref h, tout.y);
            d.DenormTransform(null, tin, out tout);
            Mix(ref h, tout.x);
            Mix(ref h, tout.y);
            FCOORD fin = new FCOORD((float)p[0] + 0.25f, (float)p[1] - 0.5f);
            d.NormTransform(null, fin, out FCOORD fout);
            Mixf(ref h, fout.x());
            Mixf(ref h, fout.y());
        }
        return h;
    }

    private static ulong TwerdHash(TWERD w)
    {
        ulong h = kBasis;
        Mix(ref h, w.latin_script ? 1 : 0);
        Mix(ref h, w.blobs.Count);
        foreach (TBLOB? b in w.blobs)
        {
            Mix(ref h, unchecked((long)TblobHash(b!)));
            Mix(ref h, unchecked((long)DenormHash(b!.denorm())));
        }
        return h;
    }

    private static string BoxwordText(BoxWord? b)
    {
        if (b == null)
        {
            return "null";
        }
        string s = N(b.length()) + ":" + BoxText(b.bounding_box());
        for (uint i = 0; i < b.length(); ++i)
        {
            s += ";" + BoxText(b.BlobBox(i));
        }
        return s;
    }

    private static string RejText(REJ r)
    {
        StringBuilder s = new StringBuilder();
        for (int f = (int)REJ_FLAGS.R_TESS_FAILURE; f <= (int)REJ_FLAGS.R_MINIMAL_REJ_ACCEPT; ++f)
        {
            s.Append(r.flag((REJ_FLAGS)f) ? '1' : '0');
        }
        s.Append(r.display_char());
        s.Append(r.perm_rejected() ? 'p' : '-');
        s.Append(r.rejected() ? 'r' : '-');
        s.Append(r.accept_if_good_quality() ? 'g' : '-');
        s.Append(r.recoverable() ? 'v' : '-');
        return s.ToString();
    }

    private static string RejmapText(REJMAP m)
    {
        string s = N(m.length()) + "/" + N(m.accept_count()) + "/" + N(m.reject_count()) + "/" +
                   (m.recoverable_rejects() ? "1" : "0") + (m.quality_recoverable_rejects() ? "1" : "0");
        for (uint i = 0; i < m.length(); ++i)
        {
            s += " " + RejText(m[i]);
        }
        return s;
    }

    private static string ChoiceText(WERD_CHOICE? c)
    {
        if (c == null)
        {
            return "null";
        }
        StringBuilder s = new StringBuilder();
        s.Append("len=").Append(N(c.length())).Append(" r=").Append(F(c.rating())).Append(" c=")
            .Append(F(c.certainty())).Append(" p=").Append(N(c.permuter())).Append(" af=")
            .Append(F(c.adjust_factor())).Append(" da=").Append(B(c.dangerous_ambig_found()))
            .Append(" so=").Append(B(c.unichars_in_script_order())).Append(" xh=").Append(F(c.min_x_height()))
            .Append(',').Append(F(c.max_x_height())).Append(" ids=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N(c.unichar_id(i)));
        }
        s.Append(" st=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N(c.state(i)));
        }
        s.Append(" ce=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(F(c.certainty(i)));
        }
        s.Append(" sp=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N((int)c.BlobPosition(i)));
        }
        s.Append(" u=").Append(HexBytes(c.unichar_string()));
        return s.ToString();
    }

    private static ulong ChoiceHash(WERD_CHOICE? c) => HashStr(ChoiceText(c));

    private static string BlobchoiceText(BLOB_CHOICE b)
    {
        return N(b.unichar_id()) + ":" + F(b.rating()) + ":" + F(b.certainty()) + ":" + N(b.fontinfo_id()) + ":" +
               N(b.fontinfo_id2()) + ":" + N(b.script_id()) + ":" + N(b.matrix_cell().col) + "/" +
               N(b.matrix_cell().row) + ":" + F(b.min_xheight()) + ":" + F(b.max_xheight()) + ":" +
               F(b.yshift()) + ":" + N((int)b.classifier());
    }

    private static ulong MatrixHash(MATRIX? m)
    {
        if (m == null)
        {
            return 0;
        }
        ulong h = kBasis;
        Mix(ref h, m.dimension());
        Mix(ref h, m.bandwidth());
        for (int col = 0; col < m.dimension(); ++col)
        {
            for (int row = col; row < m.dimension() && row < col + m.bandwidth(); ++row)
            {
                BLOB_CHOICE_LIST? list = m.get(col, row);
                if (list == null)
                {
                    Mix(ref h, -1);
                }
                else
                {
                    Mix(ref h, list.Length());
                    BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(list);
                    for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                    {
                        Mix(ref h, unchecked((long)HashStr(BlobchoiceText(it.Data()))));
                    }
                }
            }
        }
        return h;
    }

    private static string SeamText(SEAM? s)
    {
        if (s == null)
        {
            return "null";
        }
        string t = F(s.priority_) + "@" + N(s.location_.x) + "," + N(s.location_.y) + "/" + N(s.widthp_) + "/" +
                   N(s.widthn_) + "/" + N(s.num_splits_);
        for (int i = 0; i < s.num_splits_; ++i)
        {
            SPLIT sp = s.splits_[i];
            t += "[" + N(sp.point1!.pos.x) + "," + N(sp.point1.pos.y) + "-" + N(sp.point2!.pos.x) + "," +
                 N(sp.point2.pos.y) + "]";
        }
        return t;
    }

    private static string IntsText(List<int> v)
    {
        StringBuilder s = new StringBuilder();
        for (int i = 0; i < v.Count; ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N(v[i]));
        }
        return s.ToString();
    }

    private static string WordLine(WERD? w)
    {
        if (w == null)
        {
            return "null";
        }
        ulong hc = kBasis;
        C_BLOB_IT it = new C_BLOB_IT(w.cblob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            MixBox(ref hc, it.Data().bounding_box());
            Mix(ref hc, it.Data().out_list().Length());
        }
        ulong hr = kBasis;
        C_BLOB_IT rit = new C_BLOB_IT(w.rej_cblob_list());
        for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
        {
            MixBox(ref hr, rit.Data().bounding_box());
        }
        int flags = 0;
        for (int f = (int)WERD_FLAGS.W_SEGMENTED; f <= (int)WERD_FLAGS.W_INVERSE; ++f)
        {
            if (w.flag((WERD_FLAGS)f))
            {
                flags |= 1 << f;
            }
        }
        return N(w.space()) + " " + N(flags) + " " + N(w.script_id()) + " " + BoxText(w.bounding_box()) + " " +
               N(w.cblob_list().Length()) + " " + N(w.rej_cblob_list().Length()) + " " + Hex64(hc) + " " + Hex64(hr);
    }

    // Everything in a WERD_RES, as one line.
    private static string WrText(WERD_RES? r)
    {
        if (r == null)
        {
            return "null";
        }
        StringBuilder s = new StringBuilder();
        s.Append("word=").Append(WordLine(r.word));
        s.Append(" bln=").Append(BoxwordText(r.bln_boxes));
        s.Append(" row=").Append(N(r.blob_row != null ? 1 : 0));
        s.Append(" dn=").Append(Hex64(DenormHash(r.denorm)));
        s.Append(" uch=").Append(N(r.uch_set != null ? r.uch_set.size() : -1));
        s.Append(" chop=").Append(r.chopped_word != null
            ? Hex64(TwerdHash(r.chopped_word)) + "/" + N(r.chopped_word.NumBlobs())
            : "null");
        s.Append(" seams=").Append(N(r.seam_array.Count));
        foreach (SEAM sm in r.seam_array)
        {
            s.Append(';').Append(SeamText(sm));
        }
        s.Append(" bw=").Append(IntsText(r.blob_widths)).Append(" bg=").Append(IntsText(r.blob_gaps));
        s.Append(" ts=").Append(N(r.timesteps.Count)).Append(',').Append(N(r.segmented_timesteps.Count)).Append(',')
            .Append(N(r.CTC_symbol_choices.Count)).Append(',').Append(N(r.leading_space ? 1 : 0)).Append(',')
            .Append(N(r.end));
        s.Append(" rat=").Append(r.ratings != null ? Hex64(MatrixHash(r.ratings)) : "null");
        int best_index = -1;
        {
            int k = 0;
            WERD_CHOICE_IT it = new WERD_CHOICE_IT(r.best_choices);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward(), ++k)
            {
                if (ReferenceEquals(it.Data(), r.best_choice))
                {
                    best_index = k;
                }
            }
        }
        s.Append(" best=").Append(N(best_index)).Append('/').Append(ChoiceText(r.best_choice));
        s.Append(" raw=").Append(ChoiceText(r.raw_choice));
        s.Append(" ep=").Append(ChoiceText(r.ep_choice));
        s.Append(" cooked=").Append(N(r.best_choices.Length()));
        {
            WERD_CHOICE_IT it = new WERD_CHOICE_IT(r.best_choices);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                s.Append(';').Append(Hex64(ChoiceHash(it.Data())));
            }
        }
        s.Append(" bb=").Append(r.blamer_bundle != null
            ? r.blamer_bundle.IncorrectReason() + "/" + HexBytes(Latin1(r.blamer_bundle.debug()))
            : "null");
        s.Append(" rb=").Append(r.rebuild_word != null
            ? Hex64(TwerdHash(r.rebuild_word)) + "/" + N(r.rebuild_word.NumBlobs())
            : "null");
        s.Append(" box=").Append(BoxwordText(r.box_word));
        s.Append(" bs=").Append(IntsText(r.best_state));
        s.Append(" ct=");
        for (int i = 0; i < r.correct_text.Count; ++i)
        {
            s.Append(i != 0 ? "," : "").Append(HexBytes(r.correct_text[i]));
        }
        s.Append(" rej=").Append(RejmapText(r.reject_map));
        s.Append(" fl=").Append(B(r.tess_failed)).Append(B(r.tess_accepted)).Append(B(r.tess_would_adapt))
            .Append(B(r.done)).Append(B(r.small_caps)).Append(B(r.underlined)).Append(B(r.odd_size))
            .Append(B(r.budget_skipped)).Append(B(r.guessed_x_ht)).Append(B(r.guessed_caps_ht))
            .Append(B(r.combination)).Append(B(r.part_of_combo)).Append(B(r.reject_spaces))
            .Append(B(r.fontinfo != null)).Append(B(r.fontinfo2 != null));
        s.Append(" fc=").Append(N(r.fontinfo_id_count)).Append(',').Append(N(r.fontinfo_id2_count)).Append(" cr=")
            .Append(N((int)r.unlv_crunch_mode));
        s.Append(" h=").Append(F(r.x_height)).Append(',').Append(F(r.caps_height)).Append(',')
            .Append(F(r.baseline_shift)).Append(',').Append(F(r.space_certainty));
        return s.ToString();
    }

    private static string WrShort(WERD_RES? r) => Hex64(HashStr(WrText(r)));

    // ---- the test -------------------------------------------------------------------------------

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi() => Environment.GetEnvironmentVariable("CI") == "true";

    private static void Compare(List<string> actual, string[] expected, ref int pos, string what)
    {
        for (int i = 0; i < actual.Count; ++i)
        {
            Assert.True(pos < expected.Length, $"{what}: the reference ends after {i} lines.");
            if (actual[i] != expected[pos])
            {
                Assert.Fail($"{what}: line {pos + 1} differs.\nexpected: {expected[pos]}\nactual:   {actual[i]}");
            }
            pos++;
        }
    }

    private static UNICHARSET LoadLstmUnicharset(string path)
    {
        TessdataManager manager = new TessdataManager();
        Assert.True(File.Exists(path), "Missing corpus model: " + path);
        Assert.True(manager.Init(path), "Could not initialize " + path);
        TFile file = new TFile();
        Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM_UNICHARSET, file), "No lstm-unicharset in " + path);
        byte[] bytes = new byte[file.RemainingBytes];
        Assert.Equal(bytes.Length, file.Read(bytes));
        UNICHARSET u = new UNICHARSET();
        Assert.True(u.load_from_inmemory_file(bytes), "Could not load the unicharset of " + path);
        return u;
    }

    [Fact]
    public void PageResultsMatchNative()
    {
        string? expectedPath = Env("TESS_PAGERES_EXPECTED");
        string? pageresReference = Env("TESS_PAGERES_REFERENCE");
        if (expectedPath == null && pageresReference != null)
        {
            expectedPath = Path.Combine(pageresReference, "pageres-expected.txt");
        }
        string? reference = Env("TESS_WERD_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        string? corpus = Env("TESS_CORPUS_DIR");
        if (expectedPath == null || reference == null || binarize == null || corpus == null)
        {
            Assert.False(IsCi(),
                "TESS_PAGERES_EXPECTED, TESS_WERD_REFERENCE, TESS_BINARIZE_REFERENCE and TESS_CORPUS_DIR must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing pageres reference: {expectedPath}");
        full = Env("TESS_PAGERES_FULL") != null;

        UNICHARSET eng = LoadLstmUnicharset(Path.Combine(corpus, "models", "tessdata_fast", "eng.traineddata"));
        UNICHARSET ara = LoadLstmUnicharset(Path.Combine(corpus, "models", "tessdata_fast", "ara.traineddata"));

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int runs = 0;
        int corpusImages = 0;
        long lines = 0;
        bool ended = false;
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string key = t[1];
                string lang = t[2];
                string binPath;
                if (key.StartsWith("binarize/", StringComparison.Ordinal))
                {
                    binPath = Path.Combine(binarize, key.Substring("binarize/".Length));
                    if (lang == "eng")
                    {
                        corpusImages++;
                    }
                }
                else
                {
                    binPath = Path.Combine(reference, "synthetic", key.Substring("synthetic/".Length));
                }
                Assert.True(File.Exists(binPath), $"Missing image {binPath}");
                Pix bin = Pix.Read(binPath);
                Assert.Equal(1, bin.Depth);
                Assert.Equal(int.Parse(t[3], CultureInfo.InvariantCulture), bin.Width);
                Assert.Equal(int.Parse(t[4], CultureInfo.InvariantCulture), bin.Height);
                ulong seed = (ulong)(runs + 1);
                List<string> actual = RunImage(key, lang, lang == "eng" ? eng : ara, bin, seed);
                lines += actual.Count;
                Compare(actual, expected, ref pos, key + " " + lang);
                runs++;
                if (lang == "eng")
                {
                    images++;
                }
            }
            else if (line == "STANDALONE")
            {
                pos++;
                Compare(RunRej(), expected, ref pos, "REJ");
                Compare(RunBoxword(), expected, ref pos, "BoxWord");
                Compare(RunBlamer(eng, "eng", 101), expected, ref pos, "BlamerBundle eng");
                Compare(RunBlamer(ara, "ara", 102), expected, ref pos, "BlamerBundle ara");
            }
            else if (line.StartsWith("END ", StringComparison.Ordinal))
            {
                Assert.Equal(images, int.Parse(line.Substring(4), CultureInfo.InvariantCulture));
                ended = true;
            }
            else
            {
                Assert.Fail($"Unexpected line {pos + 1} in the reference: {line}");
            }
        }
        Assert.True(ended, "The reference has no END line.");
        Assert.True(images >= 6, $"Only {images} images in the reference.");
        if (IsCi())
        {
            // 7 pages and 8 blocks, thresholding method 0.
            Assert.Equal(15, corpusImages);
        }
        output.WriteLine($"images {images}, runs {runs}, result lines {lines}");
    }
}
