// The recognition results of words, the REJMAP operations and the seam scenarios for
// PageResDifferentialTests: mirrored from tests/native/pageres/harness.cpp.

using System;
using System.Collections.Generic;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using WERD_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_CHOICE>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed partial class PageResDifferentialTests
{
    // ---- unicharset and random results ----------------------------------------------------------

    private sealed class Ctx
    {
        internal UNICHARSET? u;
        internal Rng g;
        internal readonly List<int> special = new List<int>();
    }

    private static int PickId(Ctx c)
    {
        int r = c.g.Ri(8);
        if (r == 0 && c.special.Count != 0)
        {
            int i = c.g.Ri(c.special.Count);
            return c.special[i];
        }
        if (r == 1)
        {
            return 0;
        }
        int span = c.u!.size() - 3;
        int off = c.g.Ri(span);
        return 3 + off;
    }

    private static BLOB_CHOICE RandomBlobChoice(Ctx c, int col, int row)
    {
        int id = PickId(c);
        int r = c.g.Range(1, 2000);
        int ce = c.g.Range(1, 600);
        int script = c.g.Range(0, 5);
        int minx = c.g.Range(0, 20);
        int maxx = c.g.Range(20, 80);
        int ys = c.g.Range(-8, 8);
        int cls = c.g.Ri(5);
        BLOB_CHOICE bc = new BLOB_CHOICE(id, r / 16.0f, -ce / 32.0f, script, minx / 2.0f, maxx / 2.0f, ys / 4.0f,
                                         (BlobChoiceClassifier)cls);
        bc.set_matrix_cell(col, row);
        return bc;
    }

    // Fills the ratings matrix of a word with random choice lists.
    private static void FillRatings(Ctx c, WERD_RES wr)
    {
        MATRIX m = wr.ratings!;
        for (int col = 0; col < m.dimension(); ++col)
        {
            for (int row = col; row < m.dimension() && row < col + m.bandwidth(); ++row)
            {
                int fill = c.g.Ri(3);
                if (row == col || fill == 0)
                {
                    int k = c.g.Range(1, 4);
                    BLOB_CHOICE_LIST list = new BLOB_CHOICE_LIST();
                    BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(list);
                    for (int j = 0; j < k; ++j)
                    {
                        it.AddToEnd(RandomBlobChoice(c, col, row));
                    }
                    list.Sort(BLOB_CHOICE.SortByRating);
                    m.put(col, row, list);
                }
            }
        }
    }

    private static WERD_CHOICE RandomWordChoice(Ctx c, WERD_RES wr)
    {
        MATRIX m = wr.ratings!;
        int n = m.dimension();
        WERD_CHOICE wc = new WERD_CHOICE(c.u!, n);
        int pos = 0;
        while (pos < n)
        {
            int maxlen = Math.Min(3, n - pos);
            int len = c.g.Range(1, maxlen);
            BLOB_CHOICE_LIST? list = m.get(pos, pos + len - 1);
            int id;
            float rating;
            float certainty;
            int use_list = c.g.Ri(4);
            if (list != null && !list.Empty() && use_list != 0)
            {
                BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(list);
                int skip = c.g.Ri(list.Length());
                for (int i = 0; i < skip; ++i)
                {
                    it.Forward();
                }
                id = it.Data().unichar_id();
                rating = it.Data().rating();
                certainty = it.Data().certainty();
            }
            else
            {
                id = PickId(c);
                int rep = c.g.Ri(5);
                if (rep == 0 && wc.length() > 0)
                {
                    id = wc.unichar_id(wc.length() - 1);
                }
                int r = c.g.Range(1, 2000);
                int ce = c.g.Range(1, 600);
                rating = r / 16.0f;
                certainty = -ce / 32.0f;
            }
            wc.append_unichar_id_space_allocated(id, len, rating, certainty);
            pos += len;
        }
        int perm = c.g.Range(0, 12);
        int af = c.g.Range(0, 64);
        int da = c.g.Ri(5);
        wc.set_permuter((byte)perm);
        wc.set_adjust_factor(af / 32.0f);
        wc.set_dangerous_ambig_found_(da == 0);
        return wc;
    }

    // Random results for a word that has been set up: the choices logged.
    private static void MakeResults(Ctx c, WERD_RES wr, List<string> L, string tag)
    {
        int ncand = c.g.Range(1, 6);
        int maxc = c.g.Range(1, 5);
        FillRatings(c, wr);
        L.Add(tag + " ratings " + Hex64(MatrixHash(wr.ratings)));
        for (int i = 0; i < ncand; ++i)
        {
            WERD_CHOICE wc = RandomWordChoice(c, wr);
            bool is_new_raw = wr.LogNewRawChoice(wc);
            WERD_CHOICE copy = new WERD_CHOICE(wc);
            bool kept = wr.LogNewCookedChoice(maxc, false, copy);
            L.Add(tag + " cand " + N(i) + " " + B(is_new_raw) + " " + B(kept) + " " + Hex64(ChoiceHash(wc)));
        }
        L.Add(tag + " logged " + WrText(wr));
    }

    // ---- recognition of one word ----------------------------------------------------------------

    // The heavy scenario of one set-up word with results.
    private static void HeavyWord(Ctx c, WERD_RES wr, Sections S, string tag)
    {
        List<string> L = S["heavy"];
        L.Add(tag + " amb " + B(wr.IsAmbiguous()) + " " + B(wr.StatesAllValid()));
        int th = c.g.Range(0, 80);
        L.Add(tag + " altworse " + B(wr.AlternativeChoiceAdjustmentsWorseThan(th / 32.0f)));
        {
            float[] thr = new float[wr.best_choice!.length() + 1];
            Array.Fill(thr, 7.5f);
            int cs = c.g.Range(1, 40);
            int mn = c.g.Range(1, 100);
            int mx = c.g.Range(100, 300);
            int mg = c.g.Range(0, 30);
            wr.ComputeAdaptionThresholds(cs / 4.0f, mn / 8.0f, mx / 8.0f, mg / 32.0f, thr);
            StringBuilder t = new StringBuilder();
            for (int i = 0; i < thr.Length; ++i)
            {
                t.Append(i != 0 ? "," : "").Append(F(thr[i]));
            }
            L.Add(tag + " thresholds " + t);
        }
        // Copies before anything changes the choices.
        {
            WERD_RES copy = new WERD_RES(wr);
            L.Add(tag + " copy " + WrText(copy));
            WERD_RES deep = WERD_RES.deep_copy(wr);
            L.Add(tag + " deep " + WrText(deep));
            WERD_RES assigned = new WERD_RES();
            assigned.operator_assign(wr);
            L.Add(tag + " assigned " + WrText(assigned));
            WERD_RES retry = new WERD_RES();
            retry.InitForRetryRecognition(wr);
            L.Add(tag + " retry " + WrText(retry));
        }
        wr.FilterWordChoices(0);
        L.Add(tag + " filtered " + WrText(wr));
        {
            StringBuilder t = new StringBuilder();
            int len = (int)wr.best_choice.length();
            for (int i = -1; i <= len; ++i)
            {
                BLOB_CHOICE? bc = wr.GetBlobChoice(unchecked((uint)i));
                BLOB_CHOICE_LIST? bl = (i >= 0 && i < len) ? wr.GetBlobChoices(i) : null;
                t.Append(' ').Append(N(i)).Append(':').Append(bc != null ? BlobchoiceText(bc) : "null").Append(':')
                    .Append(bl != null ? N(bl.Length()) : "-");
            }
            L.Add(tag + " blobchoices" + t);
        }
        {
            StringBuilder t = new StringBuilder();
            int n = wr.blob_widths.Count;
            for (int a = 0; a < n; a += 2)
            {
                for (int b = a; b < n && b < a + 4; ++b)
                {
                    t.Append(' ').Append(N(wr.GetBlobsWidth(a, b)));
                }
                t.Append(" g").Append(N(wr.GetBlobsGap((uint)a)));
            }
            t.Append(" g").Append(N(wr.GetBlobsGap((uint)(n + 3))));
            L.Add(tag + " widths" + t);
        }
        {
            StringBuilder t = new StringBuilder();
            int n = wr.seam_array.Count;
            for (int a = -1; a <= n + 1; ++a)
            {
                for (int k = 0; k <= 3; ++k)
                {
                    t.Append(N(wr.PiecesAllNatural(a, k) ? 1 : 0));
                }
                t.Append('.');
            }
            L.Add(tag + " natural " + t);
        }
        // Replace the best choice with one of the alternatives.
        {
            int pick = c.g.Ri(wr.best_choices.Length());
            WERD_CHOICE_IT it = new WERD_CHOICE_IT(wr.best_choices);
            for (int i = 0; i < pick; ++i)
            {
                it.Forward();
            }
            wr.ReplaceBestChoice(it.Data());
            L.Add(tag + " replaced " + N(pick) + " " + WrText(wr));
        }
        wr.BestChoiceToCorrectText();
        L.Add(tag + " correct " + WrText(wr));
        {
            StringBuilder t = new StringBuilder();
            uint len = wr.best_choice.length();
            for (uint i = 0; i <= len; ++i)
            {
                for (int rtl = 0; rtl < 2; ++rtl)
                {
                    byte[]? s = wr.BestUTF8(i, rtl != 0);
                    t.Append(s != null ? HexBytes(CStr(s)) : "null").Append(',');
                }
                byte[]? r = wr.RawUTF8(i);
                t.Append(r != null ? HexBytes(CStr(r)) : "null").Append(':').Append(N((int)wr.SymbolDirection(i)))
                    .Append(' ');
            }
            t.Append(B(wr.AnyRtlCharsInWord())).Append(B(wr.AnyLtrCharsInWord())).Append(B(wr.UnicharsInReadingOrder()));
            L.Add(tag + " utf8 " + t);
            if (wr.combination)
            {
                WERD_RES c1 = WERD_RES.deep_copy(wr);
                WERD_RES c2 = WERD_RES.deep_copy(wr);
                c1.word!.set_flag(WERD_FLAGS.W_BOL, false);
                c2.word!.set_flag(WERD_FLAGS.W_EOL, true);
                c1.copy_on(c2);
                L.Add(tag + " copyon " + WordLine(c1.word));
            }
        }
        RejOps(c, wr.reject_map, L, tag + " wordrej");
        // The mergers, each on a deep copy.
        {
            WERD_RES m1 = WERD_RES.deep_copy(wr);
            m1.fix_quotes();
            L.Add(tag + " fix_quotes " + WrText(m1));
            WERD_RES m2 = WERD_RES.deep_copy(wr);
            m2.fix_hyphens();
            L.Add(tag + " fix_hyphens " + WrText(m2));
            WERD_RES m3 = WERD_RES.deep_copy(wr);
            m3.merge_tess_fails();
            L.Add(tag + " merge_tess_fails " + WrText(m3));
            WERD_RES m4 = WERD_RES.deep_copy(wr);
            int mode = c.g.Ri(3);
            Func<int, int, int> classCb = (a, b) =>
            {
                if (mode == 0)
                {
                    return a == b ? a : UNICHAR.INVALID_UNICHAR_ID;
                }
                if (mode == 1)
                {
                    return (a + b) % 3 == 0 ? (a + b) / 2 : UNICHAR.INVALID_UNICHAR_ID;
                }
                return a < b ? b : UNICHAR.INVALID_UNICHAR_ID;
            };
            Func<TBOX, TBOX, bool>? boxCb = mode == 2 ? null : (a, b) => a.right() + 3 >= b.left();
            bool merged = m4.ConditionalBlobMerge(classCb, boxCb);
            L.Add(tag + " cond " + N(mode) + " " + B(merged) + " " + WrText(m4));
            WERD_RES m5 = WERD_RES.deep_copy(wr);
            if (m5.best_choice!.length() >= 2)
            {
                int at = c.g.Ri((int)m5.best_choice.length() - 1);
                m5.MergeAdjacentBlobs((uint)at);
                L.Add(tag + " merge " + N(at) + " " + WrText(m5));
            }
            WERD_RES m6 = WERD_RES.deep_copy(wr);
            m6.CloneChoppedToRebuild();
            L.Add(tag + " clone " + WrText(m6));
            int sp = c.g.Ri(4);
            m6.SetAllScriptPositions((ScriptPos)sp);
            L.Add(tag + " allscript " + N(sp) + " " + WrText(m6));
            WERD_RES m7 = WERD_RES.deep_copy(wr);
            m7.ClearResults();
            L.Add(tag + " clearresults " + WrText(m7));
            WERD_RES m8 = WERD_RES.deep_copy(wr);
            m8.ClearWordChoices();
            m8.ClearRatings();
            L.Add(tag + " clearchoices " + WrText(m8));
            // Consume the results of a copy into a word set up the same way.
            WERD_RES m9 = WERD_RES.deep_copy(wr);
            WERD_RES target = new WERD_RES(wr.word);
            target.CopySimpleFields(wr);
            target.ConsumeWordResults(m9);
            L.Add(tag + " consume " + WrText(target) + " | " + WrText(m9));
        }
        // InsertSeam on the word itself: first a seam without splits, then one with a real split.
        {
            int n = (int)wr.chopped_word!.NumBlobs();
            int at = c.g.Ri(n);
            int lx = c.g.Range(0, 100);
            int ly = c.g.Range(0, 100);
            TPOINT loc = new TPOINT((short)lx, (short)ly);
            int pr = c.g.Range(0, 50);
            wr.InsertSeam(at, new SEAM(pr / 8.0f, loc));
            L.Add(tag + " insertseam " + N(at) + " " + WrText(wr));
            int n2 = (int)wr.chopped_word.NumBlobs();
            int at2 = c.g.Ri(n2);
            if (PickPoints(ref c.g, wr.chopped_word.blobs[at2]!, out EDGEPT? p1, out EDGEPT? p2))
            {
                int pr2 = c.g.Range(0, 50);
                wr.InsertSeam(at2, new SEAM(pr2 / 8.0f, loc, new SPLIT(p1, p2)));
                L.Add(tag + " insertseam2 " + N(at2) + " " + WrText(wr));
            }
        }
    }

    // ---- REJ and REJMAP -------------------------------------------------------------------------

    private static void SetFlagByNumber(ref REJ r, int f)
    {
        switch (f)
        {
            case 0: r.setrej_tess_failure(); break;
            case 1: r.setrej_small_xht(); break;
            case 2: r.setrej_edge_char(); break;
            case 3: r.setrej_1Il_conflict(); break;
            case 4: r.setrej_postNN_1Il(); break;
            case 5: r.setrej_rej_cblob(); break;
            case 6: r.setrej_mm_reject(); break;
            case 7: r.setrej_bad_repetition(); break;
            case 8: r.setrej_poor_match(); break;
            case 9: r.setrej_not_tess_accepted(); break;
            case 10: r.setrej_contains_blanks(); break;
            case 11: r.setrej_bad_permuter(); break;
            case 12: r.setrej_hyphen(); break;
            case 13: r.setrej_dubious(); break;
            case 14: r.setrej_no_alphanums(); break;
            case 15: r.setrej_mostly_rej(); break;
            case 16: r.setrej_xht_fixup(); break;
            case 17: r.setrej_bad_quality(); break;
            case 18: r.setrej_doc_rej(); break;
            case 19: r.setrej_block_rej(); break;
            case 20: r.setrej_row_rej(); break;
            case 21: r.setrej_unlv_rej(); break;
            case 22: r.setrej_hyphen_accept(); break;
            case 23: r.setrej_nn_accept(); break;
            case 24: r.setrej_mm_accept(); break;
            case 25: r.setrej_quality_accept(); break;
            default: r.setrej_minimal_rej_accept(); break;
        }
    }

    private static void RejOps(Ctx c, REJMAP m, List<string> L, string tag)
    {
        L.Add(tag + " " + RejmapText(m));
        if (m.length() == 0)
        {
            return;
        }
        for (int i = 0; i < 6; ++i)
        {
            uint pos = (uint)c.g.Ri((int)m.length());
            int op = c.g.Ri(28);
            ref REJ r = ref m[pos];
            if (op < 27)
            {
                SetFlagByNumber(ref r, op);
            }
            L.Add(tag + " set " + N(op) + "@" + N(pos) + " " + RejmapText(m));
        }
        int wop = c.g.Ri(12);
        switch (wop)
        {
            case 0: m.rej_word_small_xht(); break;
            case 1: m.rej_word_tess_failure(); break;
            case 2: m.rej_word_not_tess_accepted(); break;
            case 3: m.rej_word_contains_blanks(); break;
            case 4: m.rej_word_bad_permuter(); break;
            case 5: m.rej_word_xht_fixup(); break;
            case 6: m.rej_word_no_alphanums(); break;
            case 7: m.rej_word_mostly_rej(); break;
            case 8: m.rej_word_bad_quality(); break;
            case 9: m.rej_word_doc_rej(); break;
            case 10: m.rej_word_block_rej(); break;
            default: m.rej_word_row_rej(); break;
        }
        L.Add(tag + " word " + N(wop) + " " + RejmapText(m));
        REJMAP copy = new REJMAP(m);
        L.Add(tag + " copy " + RejmapText(copy));
        uint rp = (uint)c.g.Ri((int)copy.length());
        copy.remove_pos(rp);
        L.Add(tag + " remove " + N(rp) + " " + RejmapText(copy));
    }

    // ---- seams ----------------------------------------------------------------------------------

    // Two edge points of a blob that are far enough apart on one outline.
    private static bool PickPoints(ref Rng g, TBLOB blob, out EDGEPT? p1, out EDGEPT? p2)
    {
        p1 = null;
        p2 = null;
        for (TESSLINE? o = blob.outlines; o != null; o = o.next)
        {
            int n = 0;
            EDGEPT p = o.loop!;
            do
            {
                ++n;
                p = p.next!;
            } while (p != o.loop && n < 1000);
            if (n >= 8 && n < 1000)
            {
                int a = g.Ri(n);
                int gap = g.Range(3, n - 3);
                EDGEPT q = o.loop!;
                for (int i = 0; i < a; ++i)
                {
                    q = q.next!;
                }
                EDGEPT r = q;
                for (int i = 0; i < gap; ++i)
                {
                    r = r.next!;
                }
                p1 = q;
                p2 = r;
                return true;
            }
        }
        return false;
    }

    // The edge points of the first outline of a copy at the same positions as p1 and p2 of the blob.
    private static bool CopyPoints(TBLOB blob, TBLOB copy, EDGEPT p1, EDGEPT p2, out EDGEPT? c1, out EDGEPT? c2)
    {
        c1 = null;
        c2 = null;
        TESSLINE o = blob.outlines!;
        TESSLINE co = copy.outlines!;
        int idx1 = -1;
        int idx2 = -1;
        int k = 0;
        EDGEPT q = o.loop!;
        do
        {
            if (q == p1)
            {
                idx1 = k;
            }
            if (q == p2)
            {
                idx2 = k;
            }
            ++k;
            q = q.next!;
        } while (q != o.loop);
        if (idx1 >= 0 && idx2 >= 0)
        {
            c1 = co.loop;
            for (int i = 0; i < idx1; ++i)
            {
                c1 = c1!.next;
            }
            c2 = co.loop;
            for (int i = 0; i < idx2; ++i)
            {
                c2 = c2!.next;
            }
            return true;
        }
        return false;
    }

    private static void SeamScenarios(Ctx c, TWERD src, List<string> L, string tag)
    {
        TWERD w = new TWERD(src);
        int nb = (int)w.NumBlobs();
        L.Add(tag + " start " + Hex64(TwerdHash(w)));
        List<SEAM> seams = new List<SEAM>();
        SeamFunctions.start_seam_list(w, seams);
        {
            StringBuilder t = new StringBuilder();
            foreach (SEAM s in seams)
            {
                t.Append(';').Append(SeamText(s));
            }
            L.Add(tag + " startseams " + N(seams.Count) + t);
        }
        // Pieces: join and break the whole word, then a random range.
        if (nb >= 2)
        {
            SEAM.JoinPieces(seams, w.blobs, 0, nb - 1);
            L.Add(tag + " joined " + Hex64(TblobHash(w.blobs[0]!)));
            SEAM.BreakPieces(seams, w.blobs, 0, nb - 1);
            L.Add(tag + " broken " + Hex64(TwerdHash(w)));
        }
        for (int bi = 0; bi < nb && bi < 4; ++bi)
        {
            TBLOB blob = new TBLOB(w.blobs[bi]!);
            if (!PickPoints(ref c.g, blob, out EDGEPT? pp1, out EDGEPT? pp2))
            {
                L.Add(tag + " nopoints " + N(bi));
                continue;
            }
            EDGEPT p1 = pp1!;
            EDGEPT p2 = pp2!;
            string t = tag + " b" + N(bi);
            SPLIT sp = new SPLIT(p1, p2);
            L.Add(t + " split " + BoxText(sp.bounding_box()) + " " + BoxText(sp.Box12()) + " " +
                  BoxText(sp.Box21()) + " " + B(sp.UsesPoint(p1)) + B(sp.UsesPoint(p1.next!)) + " " +
                  B(sp.ContainedByBlob(blob)) + " " + B(sp.ContainedByOutline(blob.outlines!)));
            int minp = c.g.Range(1, 6);
            int mina = c.g.Range(0, 200);
            L.Add(t + " health " + B(sp.IsLittleChunk(minp, mina)) + " " + B(sp.IsHealthy(blob, minp, mina)));
            {
                int xmin = c.g.Range(-10, 20);
                int xmax = c.g.Range(30, 120);
                int ok = c.g.Range(0, 20);
                int cmw = c.g.Range(0, 30);
                int ck = c.g.Range(0, 16);
                int wk = c.g.Range(0, 16);
                L.Add(t + " priority " + F(sp.FullPriority(xmin, xmax, ok / 4.0, cmw, ck / 4.0, wk / 4.0)));
            }
            // Hide and Reveal.
            sp.Hide();
            L.Add(t + " hidden " + Hex64(TblobHash(blob)));
            sp.Reveal();
            L.Add(t + " revealed " + Hex64(TblobHash(blob)));
            // SplitOutline and UnsplitOutlines on a copy.
            {
                TBLOB copy = new TBLOB(blob);
                if (CopyPoints(blob, copy, p1, p2, out EDGEPT? cc1, out EDGEPT? cc2))
                {
                    EDGEPT c1 = cc1!;
                    SPLIT csp = new SPLIT(cc1, cc2);
                    csp.SplitOutlineList(copy.outlines!);
                    copy.ComputeBoundingBoxes();
                    L.Add(t + " splitlist " + Hex64(TblobHash(copy)) + " " + N(copy.NumOutlines()));
                    csp.UnsplitOutlineList(copy);
                    copy.ComputeBoundingBoxes();
                    L.Add(t + " unsplitlist " + Hex64(TblobHash(copy)) + " " + N(copy.NumOutlines()));
                    copy.EliminateDuplicateOutlines();
                    L.Add(t + " dedup " + Hex64(TblobHash(copy)) + " " + N(copy.NumOutlines()));
                    // make_edgept and remove_edgept next to the first point.
                    EDGEPT mid = SplitFunctions.make_edgept((short)(c1.pos.x + 1), (short)(c1.pos.y + 1), c1.next!, c1);
                    L.Add(t + " makeedgept " + Hex64(TblobHash(copy)));
                    SplitFunctions.remove_edgept(mid);
                    L.Add(t + " removeedgept " + Hex64(TblobHash(copy)));
                }
            }
            // Seams with one, two and three splits.
            {
                TPOINT loc = new TPOINT((short)((p1.pos.x + p2.pos.x) / 2), (short)((p1.pos.y + p2.pos.y) / 2));
                int pr = c.g.Range(0, 40);
                SEAM seam = new SEAM(pr / 4.0f, loc, sp);
                L.Add(t + " seam " + SeamText(seam) + " " + BoxText(seam.bounding_box()) + " " +
                      B(seam.HasAnySplits()) + B(seam.ContainedByBlob(blob)) + B(seam.UsesPoint(p1)) +
                      B(seam.SharesPosition(seam)) + B(seam.OverlappingSplits(seam)));
                int minp2 = c.g.Range(1, 6);
                int mina2 = c.g.Range(0, 200);
                L.Add(t + " seamhealth " + B(seam.IsHealthy(blob, minp2, mina2)));
                {
                    int xmin = c.g.Range(-10, 20);
                    int xmax = c.g.Range(30, 120);
                    int ok = c.g.Range(0, 20);
                    int cmw = c.g.Range(0, 30);
                    int ck = c.g.Range(0, 16);
                    int wk = c.g.Range(0, 16);
                    L.Add(t + " seampriority " + F(seam.FullPriority(xmin, xmax, ok / 4.0, cmw, ck / 4.0, wk / 4.0)));
                }
                // A second and a third seam made from other outlines or the same points, combined.
                SEAM other = new SEAM(1.5f, new TPOINT((short)(loc.x + 1), loc.y), new SPLIT(p2, p1));
                int maxd = c.g.Range(0, 6);
                int maxp = c.g.Range(0, 100);
                bool can = seam.CombineableWith(other, maxd, maxp / 4.0f);
                L.Add(t + " combineable " + B(can) + " " + B(seam.OverlappingSplits(other)) + B(seam.SharesPosition(other)));
                SEAM combined = new SEAM(seam);
                combined.CombineWith(other);
                L.Add(t + " combined " + SeamText(combined));
                {
                    int xmin = c.g.Range(-10, 20);
                    int xmax = c.g.Range(30, 120);
                    int ok = c.g.Range(0, 20);
                    L.Add(t + " combinedpriority " + F(combined.FullPriority(xmin, xmax, ok / 4.0, 10, 1.5, 0.5)) + " " +
                          Hex64(TblobHash(blob)));
                }
                SEAM nosplit = new SEAM(0.5f, loc);
                combined.CombineWith(nosplit);
                L.Add(t + " combined2 " + SeamText(combined) + " " + B(combined.CombineableWith(nosplit, 100, 1000.0f)));
                // FindBlobWidth and PrepareToInsertSeam with the word's seams.
                List<SEAM> with = new List<SEAM>(seams);
                SEAM ins = new SEAM(seam);
                int at = c.g.Ri(nb);
                bool prep = ins.PrepareToInsertSeam(seams, w.blobs, at, true);
                L.Add(t + " prepare " + N(at) + " " + B(prep) + " " + SeamText(ins));
                bool prep2 = ins.PrepareToInsertSeam(seams, w.blobs, at, false);
                bool fbw = ins.FindBlobWidth(w.blobs, bi, true);
                L.Add(t + " findwidth " + B(prep2) + " " + B(fbw) + " " + SeamText(ins));
                with.Insert(at, ins);
                StringBuilder wt = new StringBuilder();
                foreach (SEAM s in with)
                {
                    wt.Append(';').Append(SeamText(s));
                }
                L.Add(t + " withseams" + wt);
                ins.FinalizeSeam();
                L.Add(t + " finalized " + Hex64(TblobHash(blob)) + " " + B(p1.IsChopPt()) + B(p2.IsChopPt()));
                // Hide and Reveal through the seam, ApplySeam and UndoSeam on copies.
                seam.Hide();
                L.Add(t + " seamhidden " + Hex64(TblobHash(blob)));
                seam.Reveal();
                L.Add(t + " seamrevealed " + Hex64(TblobHash(blob)));
                int italic = c.g.Ri(2);
                TBLOB ab = new TBLOB(blob);
                // Points of the copy at the same positions as p1 and p2.
                if (CopyPoints(blob, ab, p1, p2, out EDGEPT? ac1, out EDGEPT? ac2))
                {
                    SEAM aseam = new SEAM(seam.priority(), loc, new SPLIT(ac1, ac2));
                    TBLOB other_blob = new TBLOB();
                    aseam.ApplySeam(italic != 0, ab, other_blob);
                    L.Add(t + " applied " + N(italic) + " " + Hex64(TblobHash(ab)) + " " + Hex64(TblobHash(other_blob)));
                    aseam.UndoSeam(ab, other_blob);
                    L.Add(t + " undone " + Hex64(TblobHash(ab)));
                }
            }
        }
        // JoinPieces and BreakPieces for a random range with the no-split seams.
        if (nb >= 3)
        {
            int first = c.g.Ri(nb - 1);
            int last = c.g.Range(first + 1, nb - 1);
            SEAM.JoinPieces(seams, w.blobs, first, last);
            L.Add(tag + " rangejoin " + N(first) + " " + N(last) + " " + Hex64(TblobHash(w.blobs[first]!)));
            SEAM.BreakPieces(seams, w.blobs, first, last);
            L.Add(tag + " rangebreak " + Hex64(TwerdHash(w)));
        }
    }
}
