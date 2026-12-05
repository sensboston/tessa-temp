// The page structure, the walks, the edits and the recognition of a page for PageResDifferentialTests:
// mirrored from tests/native/pageres/harness.cpp.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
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
using WERD_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_RES>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed partial class PageResDifferentialTests
{
    // ---- page structure -------------------------------------------------------------------------

    private static void CopyOutlines(C_OUTLINE_LIST src, C_OUTLINE_LIST dest)
    {
        C_OUTLINE_IT from = new C_OUTLINE_IT(src);
        C_OUTLINE_IT to = new C_OUTLINE_IT(dest);
        for (from.MarkCyclePt(); !from.CycledList(); from.Forward())
        {
            to.AddToEnd(C_OUTLINE.deep_copy(from.Data()));
        }
    }

    private sealed class Page
    {
        internal readonly BLOCK_LIST blocks = new BLOCK_LIST();
        internal readonly List<WERD> words = new List<WERD>(); // all the words on the rows, in order
    }

    // The blobs in text-line order: a total order of (band, x middle, box, index).
    private struct BlobKey
    {
        internal int band;
        internal int xm;
        internal TBOX box;
        internal int index;
        internal C_BLOB blob;
    }

    private static int KeyCompare(BlobKey a, BlobKey b)
    {
        // key_less(a, b): a sorts before b.
        if (a.band != b.band)
        {
            return a.band > b.band ? -1 : 1;
        }
        if (a.xm != b.xm)
        {
            return a.xm < b.xm ? -1 : 1;
        }
        if (a.box.left() != b.box.left())
        {
            return a.box.left() < b.box.left() ? -1 : 1;
        }
        if (a.box.bottom() != b.box.bottom())
        {
            return a.box.bottom() < b.box.bottom() ? -1 : 1;
        }
        if (a.box.right() != b.box.right())
        {
            return a.box.right() < b.box.right() ? -1 : 1;
        }
        if (a.box.top() != b.box.top())
        {
            return a.box.top() < b.box.top() ? -1 : 1;
        }
        return a.index < b.index ? -1 : (a.index > b.index ? 1 : 0);
    }

    // Builds words, rows and blocks from copies of the blobs in good. The random draws are made in a fixed
    // order.
    private static Page BuildPage(C_BLOB_LIST good, ref Rng gref)
    {
        Rng g = gref;
        Page page = new Page();
        List<BlobKey> keys = new List<BlobKey>();
        {
            C_BLOB_IT it = new C_BLOB_IT(good);
            int index = 0;
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                if (index >= kMaxBlobs)
                {
                    break;
                }
                C_BLOB copy = C_BLOB.deep_copy(it.Data());
                TBOX b = copy.bounding_box();
                BlobKey k = new BlobKey();
                k.band = ((b.bottom() + b.top()) / 2) / 40;
                k.xm = (b.left() + b.right()) / 2;
                k.box = b;
                k.index = index;
                k.blob = copy;
                keys.Add(k);
                ++index;
            }
        }
        keys.Sort(KeyCompare);
        // Words.
        int pos = 0;
        while (pos < keys.Count)
        {
            int size = g.Range(1, 5);
            C_BLOB_LIST group = new C_BLOB_LIST();
            C_BLOB_IT git = new C_BLOB_IT(group);
            for (int i = 0; i < size && pos < keys.Count; ++i, ++pos)
            {
                git.AddToEnd(keys[pos].blob);
            }
            int blanks = g.Range(0, 3);
            WERD word = new WERD(group, (byte)blanks, null);
            int rep = g.Ri(14);
            int fuzzy = g.Ri(5);
            int inverse = g.Ri(12);
            word.set_flag(WERD_FLAGS.W_REP_CHAR, rep == 0);
            word.set_flag(WERD_FLAGS.W_FUZZY_NON, fuzzy == 0);
            word.set_flag(WERD_FLAGS.W_INVERSE, inverse == 0);
            page.words.Add(word);
        }
        // Rows.
        List<ROW> rows = new List<ROW>();
        pos = 0;
        while (pos < page.words.Count)
        {
            int group = g.Range(1, 7);
            group = Math.Min(group, page.words.Count - pos);
            TBOX box = new TBOX();
            for (int i = 0; i < group; ++i)
            {
                box += page.words[pos + i].bounding_box();
            }
            int left = box.left();
            int right = box.right();
            int segs = g.Range(1, 3);
            int[] xstarts = new int[segs + 1];
            for (int i = 0; i <= segs; ++i)
            {
                xstarts[i] = left + (right - left + 1) * i / segs;
            }
            double[] coeffs = new double[segs * 3];
            for (int i = 0; i < segs; ++i)
            {
                int slope = g.Range(-2, 2);
                coeffs[i * 3] = 0.0;
                coeffs[i * 3 + 1] = slope / 64.0;
                coeffs[i * 3 + 2] = box.bottom();
            }
            int height = box.top() - box.bottom();
            float x_height = Math.Max(2.0f, height * 0.6f);
            float asc = height * 0.25f;
            float desc = -(height * 0.15f);
            int wild = g.Ri(4);
            if (wild == 0)
            {
                int xh = g.Range(4, 60);
                int a = g.Range(0, 40);
                int d = g.Range(0, 40);
                x_height = xh / 2.0f;
                asc = a / 4.0f;
                desc = -d / 4.0f;
            }
            int kern = g.Range(0, 5);
            int space = g.Range(3, 20);
            ROW row = new ROW(segs, xstarts, coeffs, x_height, asc, desc, (short)kern, (short)space);
            WERD_IT wit = new WERD_IT(row.word_list());
            for (int i = 0; i < group; ++i)
            {
                wit.AddToEnd(page.words[pos + i]);
            }
            row.recalc_bounding_box();
            int body = g.Ri(5);
            if (body == 0)
            {
                int bs = g.Range(4, 60);
                row.set_body_size(bs / 2.0f);
            }
            int with_empty = g.Ri(9);
            if (with_empty == 0)
            {
                C_BLOB_LIST none = new C_BLOB_LIST();
                WERD empty = new WERD(none, 1, null);
                wit.AddToEnd(empty);
            }
            rows.Add(row);
            pos += group;
        }
        // Blocks: up to four, one of them without rows, one that is not text, rotations and paragraphs.
        BLOCK_IT bit = new BLOCK_IT(page.blocks);
        int rpos = 0;
        int nblocks = Math.Min(4, rows.Count);
        int blockIndex = 0;
        int empty_at = g.Ri(3);
        PARA? para = null;
        Rng gl = g;
        void AddBlock(int group, int idx, bool is_empty)
        {
            TBOX box = new TBOX();
            for (int i = 0; i < group; ++i)
            {
                box += rows[rpos + i].bounding_box();
            }
            int xmin = Math.Max(box.left() - 5, -32000);
            int ymin = Math.Max(box.bottom() - 5, -32000);
            int xmax = Math.Min(box.right() + 5, 32000);
            int ymax = Math.Min(box.top() + 5, 32000);
            if (is_empty)
            {
                xmin = 0;
                ymin = 0;
                xmax = 10;
                ymax = 10;
            }
            string name = "block" + N(idx);
            BLOCK block = new BLOCK(name, idx % 2 == 0, 1, 5, (short)xmin, (short)ymin, (short)xmax, (short)ymax);
            int rot = gl.Ri(5);
            if (rot == 1)
            {
                block.set_re_rotation(new FCOORD(0.0f, 1.0f));
            }
            else if (rot == 2)
            {
                block.set_re_rotation(new FCOORD(-1.0f, 0.0f));
            }
            else if (rot == 3)
            {
                block.set_re_rotation(new FCOORD(0.0f, -1.0f));
            }
            int nontext = gl.Ri(7);
            if (nontext == 0 && !is_empty)
            {
                ICOORDELT_LIST points = new ICOORDELT_LIST();
                ICOORDELT_IT pit = new ICOORDELT_IT(points);
                int[][] pts = { new[] { xmin, ymin }, new[] { xmin, ymax }, new[] { xmax, ymax }, new[] { xmax, ymin } };
                foreach (int[] p in pts)
                {
                    pit.AddToEnd(new ICOORDELT((short)p[0], (short)p[1]));
                }
                block.pdblk.set_poly_block(new POLY_BLOCK(points, PolyBlockType.PT_FLOWING_IMAGE));
            }
            ROW_IT rit = new ROW_IT(block.row_list());
            PARA_IT para_it = new PARA_IT(block.para_list());
            for (int i = 0; i < group; ++i)
            {
                ROW row = rows[rpos + i];
                int newpara = gl.Ri(3);
                int nopara = gl.Ri(6);
                if (para == null || newpara == 0)
                {
                    para = new PARA();
                    para_it.AddToEnd(para);
                }
                if (nopara != 0)
                {
                    row.set_para(para);
                }
                rit.AddToEnd(row);
            }
            bit.AddToEnd(block);
            rpos += group;
        }
        while (rpos < rows.Count && blockIndex < nblocks)
        {
            if (blockIndex == empty_at)
            {
                AddBlock(0, blockIndex, true);
                ++blockIndex;
                continue;
            }
            int group = (blockIndex == nblocks - 1)
                ? rows.Count - rpos
                : Math.Max(1, (rows.Count - rpos) / (nblocks - blockIndex));
            group = Math.Min(group, rows.Count - rpos);
            AddBlock(group, blockIndex, false);
            ++blockIndex;
            para = null;
        }
        if (empty_at >= blockIndex)
        {
            AddBlock(0, blockIndex, true);
        }
        gref = gl;
        return page;
    }

    // The page as lines: blocks, rows and words of the results.
    private static List<string> PageLines(PAGE_RES p)
    {
        List<string> lines = new List<string>();
        lines.Add("page " + N(p.char_count) + " " + N(p.rej_count) + " " + B(p.rejected) + " " +
                  IntsText(p.blame_reasons) + " " + N(p.misadaption_log.Count));
        BLOCK_RES_IT bit = new BLOCK_RES_IT(p.block_res_list);
        int bi = 0;
        for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward(), ++bi)
        {
            BLOCK_RES b = bit.Data();
            lines.Add("block " + N(bi) + " " + N(b.char_count) + " " + N(b.rej_count) + " " + N(b.font_class) + " " +
                      N(b.row_count) + " " + F(b.x_height) + " " + B(b.font_assigned) + " rows=" +
                      N(b.row_res_list.Length()));
            ROW_RES_IT rit = new ROW_RES_IT(b.row_res_list);
            int ri = 0;
            for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward(), ++ri)
            {
                ROW_RES r = rit.Data();
                lines.Add(" row " + N(ri) + " " + N(r.char_count) + " " + N(r.rej_count) + " " +
                          N(r.whole_word_rej_count) + " words=" + N(r.word_res_list.Length()) + " rw=" +
                          N(r.row!.word_list().Length()));
                WERD_RES_IT wit = new WERD_RES_IT(r.word_res_list);
                int wi = 0;
                for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward(), ++wi)
                {
                    lines.Add("  w " + N(wi) + " " + WrShort(wit.Data()));
                }
            }
        }
        return lines;
    }

    // The index of a word result in the page: "block.row.word" or "-".
    private sealed class WordIndex
    {
        private readonly Dictionary<object, string> words = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, string> rows = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, string> blocks = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);

        internal WordIndex(PAGE_RES p)
        {
            BLOCK_RES_IT bit = new BLOCK_RES_IT(p.block_res_list);
            int bi = 0;
            for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward(), ++bi)
            {
                blocks[bit.Data()] = N(bi);
                ROW_RES_IT rit = new ROW_RES_IT(bit.Data().row_res_list);
                int ri = 0;
                for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward(), ++ri)
                {
                    rows[rit.Data()] = N(bi) + "." + N(ri);
                    WERD_RES_IT wit = new WERD_RES_IT(rit.Data().word_res_list);
                    int wi = 0;
                    for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward(), ++wi)
                    {
                        words[wit.Data()] = N(bi) + "." + N(ri) + "." + N(wi);
                    }
                }
            }
        }

        internal string Word(WERD_RES? w) => w == null ? "-" : words.TryGetValue(w, out string? s) ? s : "?";

        internal string Row(ROW_RES? r) => r == null ? "-" : rows.TryGetValue(r, out string? s) ? s : "?";

        internal string Block(BLOCK_RES? b) => b == null ? "-" : blocks.TryGetValue(b, out string? s) ? s : "?";
    }

    private static string ItText(PAGE_RES_IT it, WordIndex idx, StrongBox<WERD_CHOICE?>? prev_best)
    {
        string s = idx.Block(it.prev_block()) + "|" + idx.Row(it.prev_row()) + "|" + idx.Word(it.prev_word()) + " " +
                   idx.Block(it.block()) + "|" + idx.Row(it.row()) + "|" + idx.Word(it.word()) + " " +
                   idx.Block(it.next_block()) + "|" + idx.Row(it.next_row()) + "|" + idx.Word(it.next_word());
        if (prev_best != null)
        {
            s += " pb=" + Hex64(ChoiceHash(prev_best.Value));
        }
        return s;
    }

    // ---- page walks and edits -------------------------------------------------------------------

    private static PAGE_RES_IT At(PAGE_RES p, int k)
    {
        PAGE_RES_IT it = new PAGE_RES_IT(p);
        for (int i = 0; i < k && it.word() != null; ++i)
        {
            it.forward();
        }
        return it;
    }

    private static int CountWords(PAGE_RES p)
    {
        int n = 0;
        PAGE_RES_IT it = new PAGE_RES_IT(p);
        while (it.word() != null)
        {
            ++n;
            it.forward();
        }
        return n;
    }

    // Walks the page with one of the forward functions, one line per step.
    private static List<string> Walk(PAGE_RES p, StrongBox<WERD_CHOICE?> prev, int mode)
    {
        List<string> lines = new List<string>();
        PAGE_RES_IT it = new PAGE_RES_IT(p);
        if (mode == 1 || mode == 2 || mode == 3)
        {
            it.restart_page_with_empties();
        }
        for (int step = 0; step < 3000; ++step)
        {
            WordIndex idx = new WordIndex(p);
            lines.Add(N(step) + " " + ItText(it, idx, prev));
            if (mode == 0)
            {
                if (it.word() == null)
                {
                    break;
                }
                it.forward();
            }
            else
            {
                if (it.block() == null)
                {
                    break;
                }
                if (mode == 1)
                {
                    it.forward_with_empties();
                }
                else if (mode == 2)
                {
                    it.forward_paragraph();
                }
                else
                {
                    it.forward_block();
                }
            }
        }
        return lines;
    }

    private static WERD MakeFakeWord(List<TBOX> boxes)
    {
        C_BLOB_LIST blobs = new C_BLOB_LIST();
        C_BLOB_IT it = new C_BLOB_IT(blobs);
        foreach (TBOX b in boxes)
        {
            it.AddAfterThenMove(C_BLOB.FakeBlob(b));
        }
        return new WERD(blobs, 1, null);
    }

    private static WERD_RES LstmWord(List<TBOX> boxes, UNICHARSET u)
    {
        WERD_RES r = new WERD_RES(MakeFakeWord(boxes));
        r.combination = true;
        r.SetupFake(u);
        return r;
    }

    private static WERD_RES WholeWord(WERD_RES input, UNICHARSET u)
    {
        WERD_RES r = new WERD_RES();
        r.InitForRetryRecognition(input);
        r.SetupFake(u);
        return r;
    }

    // True if MakeCurrentWordFuzzy can run without failing an assertion.
    private static bool CanFuzzy(PAGE_RES_IT it)
    {
        WERD_RES wr = it.word()!;
        WERD rw = wr.word!;
        if (rw.flag(WERD_FLAGS.W_FUZZY_SP) || rw.flag(WERD_FLAGS.W_FUZZY_NON))
        {
            return true;
        }
        if (!wr.combination)
        {
            return true;
        }
        WERD_RES_IT wit = new WERD_RES_IT(it.row()!.word_res_list);
        for (wit.MarkCyclePt(); !wit.CycledList() && wit.Data() != wr; wit.Forward())
        {
        }
        wit.Forward();
        WERD_RES next = wit.Data();
        if (!next.part_of_combo)
        {
            return false;
        }
        return !(next.word!.flag(WERD_FLAGS.W_FUZZY_SP) || next.word.flag(WERD_FLAGS.W_FUZZY_NON));
    }

    private static void Edits(Ctx c, PAGE_RES res, StrongBox<WERD_CHOICE?> prev, Sections S)
    {
        UNICHARSET u = c.u!;
        List<string> L = S["edits"];
        for (int round = 0; round < 14; ++round)
        {
            int n = CountWords(res);
            if (n == 0)
            {
                break;
            }
            int k = c.g.Ri(n);
            PAGE_RES_IT it = At(res, k);
            WERD_RES cur = it.word()!;
            bool has_blobs = !cur.word!.cblob_list().Empty();
            int op = c.g.Ri(7);
            string desc = "r" + N(round) + " k" + N(k) + " op" + N(op);
            if (op == 0 && has_blobs)
            {
                TBOX wb = cur.word.bounding_box();
                int dx = c.g.Range(0, 3);
                int l = wb.left() + dx;
                int r = wb.right() + dx + 1;
                List<TBOX> boxes = new List<TBOX>();
                boxes.Add(new TBOX((short)l, wb.bottom(), (short)r, wb.top()));
                WERD nw = MakeFakeWord(boxes);
                WERD_RES nr = it.InsertSimpleCloneWord(cur, nw);
                nr.SetupFake(u);
                desc += " insert";
            }
            else if ((op == 1 || op == 2) && has_blobs)
            {
                int count = c.g.Range(1, 3);
                int whole = c.g.Ri(3);
                PointerVector<WERD_RES> words = new PointerVector<WERD_RES>();
                TBOX wb = cur.word.bounding_box();
                int width = wb.width();
                if (whole == 0)
                {
                    words.push_back(WholeWord(cur, u));
                }
                for (int j = 0; j < count; ++j)
                {
                    int x0 = wb.left() + width * j / count;
                    int x1 = wb.left() + width * (j + 1) / count;
                    int m = c.g.Range(1, 3);
                    List<TBOX> boxes = new List<TBOX>();
                    for (int b = 0; b < m; ++b)
                    {
                        int l = x0 + (x1 - x0) * b / m;
                        int r = x0 + (x1 - x0) * (b + 1) / m;
                        if (r <= l)
                        {
                            r = l + 1;
                        }
                        boxes.Add(new TBOX((short)l, wb.bottom(), (short)r, wb.top()));
                    }
                    words.push_back(LstmWord(boxes, u));
                }
                it.ReplaceCurrentWord(words);
                desc += " replace" + N(count) + "/" + N(whole);
            }
            else if (op == 3)
            {
                it.DeleteCurrentWord();
                desc += " delete";
            }
            else if (op == 4)
            {
                if (CanFuzzy(it))
                {
                    it.MakeCurrentWordFuzzy();
                    desc += " fuzzy";
                }
            }
            else if (op == 5)
            {
                int len = c.g.Range(0, 5);
                cur.reject_map.initialise((uint)len);
                RejOps(c, cur.reject_map, S["edits_rej"], desc);
                it.rej_stat_word();
                desc += " rejstat";
            }
            else if (op == 6)
            {
                PointerVector<WERD_RES> none = new PointerVector<WERD_RES>();
                it.ReplaceCurrentWord(none);
                desc += " replace0";
            }
            WordIndex idx = new WordIndex(res);
            L.Add(desc + " | " + ItText(it, idx, prev) + " | " + Hex64(HashLines(PageLines(res))));
        }
        S["edits_final"] = PageLines(res);
    }

    // ---- recognition of a page ------------------------------------------------------------------

    private static void RecognizePage(Ctx c, PAGE_RES res, Sections S)
    {
        PAGE_RES_IT it = new PAGE_RES_IT(res);
        int count = 0;
        int heavy = 0;
        for (WERD_RES? w = it.word(); w != null && count < kMaxSetupWords; w = it.forward())
        {
            ROW row = it.row()!.row!;
            BLOCK block = it.block()!.block!;
            int nm = c.g.Ri(4);
            int norm_mode = nm == 0 ? 0 : 1;
            int ub = c.g.Ri(4);
            int grow = c.g.Range(0, 10);
            TBOX wb = w.word!.bounding_box();
            TBOX nb = wb;
            nb.pad(grow, grow / 2);
            int nu = c.g.Ri(5);
            int bd = c.g.Ri(3);
            int dt = c.g.Ri(2);
            bool ok = w.SetupForRecognition(c.u!, null, null, norm_mode, ub == 0 ? nb : (TBOX?)null, nu == 0,
                                            bd == 0, dt == 0, row, block);
            string tag = "w" + N(count);
            S["setup"].Add(tag + " " + N(norm_mode) + " " + B(ok) + " " + WrText(w));
            if (ok && w.chopped_word!.NumBlobs() > 0)
            {
                MakeResults(c, w, S["recog"], tag);
                if (heavy < kMaxHeavyWords)
                {
                    SeamScenarios(c, w.chopped_word, S["seams"], tag);
                    HeavyWord(c, w, S, tag);
                    ++heavy;
                }
                else
                {
                    int pick = c.g.Ri(w.best_choices.Length());
                    WERD_CHOICE_IT cit = new WERD_CHOICE_IT(w.best_choices);
                    for (int i = 0; i < pick; ++i)
                    {
                        cit.Forward();
                    }
                    w.ReplaceBestChoice(cit.Data());
                    w.BestChoiceToCorrectText();
                    S["replace"].Add(tag + " " + N(pick) + " " + WrText(w));
                }
            }
            ++count;
        }
    }

    // ---- images ---------------------------------------------------------------------------------

    private static List<string> RunImage(string key, string lang, UNICHARSET u, Pix bin, ulong seed)
    {
        List<string> output = new List<string>();
        int w = bin.Width;
        int h = bin.Height;
        PDBLK blk = new PDBLK(0, 0, (short)w, (short)h);
        C_OUTLINE_LIST baseList = new C_OUTLINE_LIST();
        C_OUTLINE_IT oit = new C_OUTLINE_IT(baseList);
        ScanEdg.block_edges(new Image(bin), blk, oit);
        int n = baseList.Length();
        output.Add("I " + key + " " + lang + " " + N(w) + " " + N(h) + " " + N(n));
        Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0xABCDEFUL) };
        g.Next();
        g.Next();
        C_BLOB_LIST good = new C_BLOB_LIST();
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB_LIST bad = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good);
            C_BLOB_IT bi = new C_BLOB_IT(bad);
            C_BLOB.ConstructBlobsFromOutlines(true, ol, gi, bi);
        }
        Ctx c = new Ctx();
        c.u = u;
        c.g = new Rng { state = unchecked(seed * 0xD1B54A32D192ED03UL + 0x1234UL) };
        c.g.Next();
        c.g.Next();
        string[] special_chars = { "\"", "'", "`", "-", "~", "‘", "’" };
        foreach (string sc in special_chars)
        {
            if (u.contains_unichar(sc))
            {
                c.special.Add(u.unichar_to_id(sc));
            }
        }
        Sections S = new Sections();
        // Two identical structures, one for each merge mode.
        Rng gm = g;
        Page page_m = BuildPage(good, ref gm);
        Rng gn = g;
        Page page_n = BuildPage(good, ref gn);
        g = gm;
        StrongBox<WERD_CHOICE?> prev_m = new StrongBox<WERD_CHOICE?>(null);
        StrongBox<WERD_CHOICE?> prev_n = new StrongBox<WERD_CHOICE?>(null);
        PAGE_RES res_m = new PAGE_RES(true, page_m.blocks, prev_m);
        PAGE_RES res_n = new PAGE_RES(false, page_n.blocks, prev_n);
        S["page_merge"] = PageLines(res_m);
        S["page_nomerge"] = PageLines(res_n);
        for (int mode = 0; mode < 4; ++mode)
        {
            S["walk" + N(mode)] = Walk(res_m, prev_m, mode);
        }
        S["walk_nomerge"] = Walk(res_n, prev_n, 0);
        {
            // restart_row, start_block, cmp from several positions.
            List<string> L = S["positions"];
            int words = CountWords(res_m);
            for (int i = 0; i < 6 && words > 0; ++i)
            {
                int k = g.Ri(words);
                PAGE_RES_IT it = At(res_m, k);
                WordIndex idx = new WordIndex(res_m);
                string before = ItText(it, idx, prev_m);
                WERD_RES? r = it.restart_row();
                string after_row = ItText(it, idx, prev_m) + " " + idx.Word(r);
                PAGE_RES_IT it2 = At(res_m, k);
                WERD_RES? b1 = it2.start_block(true);
                string after_block = ItText(it2, idx, prev_m) + " " + idx.Word(b1);
                PAGE_RES_IT it3 = At(res_m, k);
                WERD_RES? b2 = it3.start_block(false);
                string after_block2 = ItText(it3, idx, prev_m) + " " + idx.Word(b2);
                int k2 = g.Ri(words);
                PAGE_RES_IT other = At(res_m, k2);
                PAGE_RES_IT start = At(res_m, k);
                L.Add(N(k) + "/" + N(k2) + " " + before + " | " + after_row + " | " + after_block + " | " +
                      after_block2 + " | cmp " + N(start.cmp(other)) + N(other.cmp(start)) + N(start.cmp(start)) +
                      " eq " + B(start.operator_eq(other)) + B(start.operator_ne(other)) + B(start.operator_eq(start)));
            }
            PAGE_RES_IT end = new PAGE_RES_IT(res_m);
            while (end.word() != null)
            {
                end.forward();
            }
            PAGE_RES_IT first = new PAGE_RES_IT(res_m);
            L.Add("end " + N(first.cmp(end)) + N(end.cmp(first)) + N(end.cmp(end)));
        }
        // Recognition.
        RecognizePage(c, res_m, S);
        S["recognized_page"] = PageLines(res_m);
        S["walk_recognized"] = Walk(res_m, prev_m, 0);
        Edits(c, res_m, prev_m, S);
        S["walk_edited"] = Walk(res_m, prev_m, 1);
        S.Write(output);
        output.Add("ENDIMAGE");
        return output;
    }
}
