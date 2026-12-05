// The standalone cases (REJ and REJMAP, BoxWord, BlamerBundle) for PageResDifferentialTests: mirrored
// from tests/native/pageres/harness.cpp.

using System;
using System.Collections.Generic;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;

namespace Tesseract.Tests.CCStruct;

public sealed partial class PageResDifferentialTests
{
    // ---- standalone: REJ and REJMAP -------------------------------------------------------------

    private static List<string> RunRej()
    {
        List<string> output = new List<string>();
        Ctx c = new Ctx();
        c.u = null;
        Sections S = new Sections();
        List<string> L = S["rej"];
        for (int scenario = 0; scenario < 60; ++scenario)
        {
            c.g = new Rng { state = unchecked((ulong)(scenario + 1) * 0x9E3779B97F4A7C15UL + 0x77UL) };
            c.g.Next();
            c.g.Next();
            int len = c.g.Range(0, 12);
            REJMAP m = new REJMAP();
            m.initialise((uint)len);
            RejOps(c, m, L, "s" + N(scenario));
            REJMAP assigned = new REJMAP();
            assigned.operator_assign(m);
            L.Add("s" + N(scenario) + " assigned " + RejmapText(assigned));
            assigned.initialise(2);
            L.Add("s" + N(scenario) + " reinit " + RejmapText(assigned) + " " + RejmapText(m));
        }
        // Every single flag, and every flag followed by every accept flag.
        {
            List<string> F2 = S["rej_flags"];
            for (int f = 0; f < 27; ++f)
            {
                REJMAP m = new REJMAP();
                m.initialise(1);
                SetFlagByNumber(ref m[0], f);
                F2.Add(N(f) + " " + RejmapText(m));
                for (int f2 = 0; f2 < 27; ++f2)
                {
                    REJMAP m2 = new REJMAP();
                    m2.initialise(1);
                    SetFlagByNumber(ref m2[0], f);
                    SetFlagByNumber(ref m2[0], f2);
                    F2.Add(N(f) + "+" + N(f2) + " " + RejmapText(m2));
                }
            }
        }
        output.Add("I rej - - 0 0 0");
        S.Write(output);
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone: BoxWord --------------------------------------------------------------------

    private static TBLOB RectBlob(TBOX b)
    {
        EDGEPT[] pts = new EDGEPT[4];
        for (int i = 0; i < 4; ++i)
        {
            pts[i] = new EDGEPT();
        }
        pts[0].pos = new TPOINT(b.left(), b.bottom());
        pts[1].pos = new TPOINT(b.left(), b.top());
        pts[2].pos = new TPOINT(b.right(), b.top());
        pts[3].pos = new TPOINT(b.right(), b.bottom());
        for (int i = 0; i < 4; ++i)
        {
            pts[i].next = pts[(i + 1) % 4];
            pts[i].prev = pts[(i + 3) % 4];
        }
        TBLOB blob = new TBLOB();
        blob.outlines = TESSLINE.BuildFromOutlineList(pts[0]);
        return blob;
    }

    private static TBOX RandomBox(ref Rng g, int lo, int hi)
    {
        int x = g.Range(lo, hi);
        int y = g.Range(lo, hi);
        int w = g.Range(1, 30);
        int hh = g.Range(1, 30);
        return new TBOX((short)x, (short)y, (short)(x + w), (short)(y + hh));
    }

    private static readonly float[][] kRotations =
    {
        new[] { 1.0f, 0.0f }, new[] { 0.0f, 1.0f }, new[] { -1.0f, 0.0f }, new[] { 0.0f, -1.0f },
    };

    private static List<string> RunBoxword()
    {
        List<string> output = new List<string>();
        Sections S = new Sections();
        List<string> L = S["boxword"];
        for (int scenario = 0; scenario < 50; ++scenario)
        {
            Rng g = new Rng { state = unchecked((ulong)(scenario + 1) * 0x9E3779B97F4A7C15UL + 0x99UL) };
            g.Next();
            g.Next();
            string tag = "s" + N(scenario);
            BoxWord bw = new BoxWord();
            int n = g.Range(0, 8);
            for (int i = 0; i < n; ++i)
            {
                int at_index = g.Ri(i + 3);
                TBOX b = RandomBox(ref g, -20, 100);
                bw.InsertBox((uint)at_index, b);
            }
            L.Add(tag + " built " + BoxwordText(bw));
            if (bw.length() > 0)
            {
                int idx = g.Ri((int)bw.length());
                TBOX b = RandomBox(ref g, 0, 50);
                bw.ChangeBox((uint)idx, b);
                L.Add(tag + " change " + N(idx) + " " + BoxwordText(bw));
            }
            {
                BoxWord copy = new BoxWord(bw);
                BoxWord assigned = new BoxWord();
                assigned.operator_assign(bw);
                int s = g.Range(0, 10);
                int e = g.Range(0, 10);
                copy.MergeBoxes((uint)s, (uint)e);
                L.Add(tag + " merge " + N(s) + " " + N(e) + " " + BoxwordText(copy) + " | " + BoxwordText(assigned));
            }
            if (bw.length() > 0)
            {
                int idx = g.Ri((int)bw.length());
                BoxWord copy = new BoxWord(bw);
                copy.DeleteBox((uint)idx);
                L.Add(tag + " delete " + N(idx) + " " + BoxwordText(copy));
                copy.DeleteAllBoxes();
                L.Add(tag + " deleteall " + BoxwordText(copy));
            }
            // A TWERD of rectangles (normalized) for ProcessMatchedBlobs and CopyFromNormalized.
            {
                TWERD tw = new TWERD();
                for (uint i = 0; i < bw.length(); ++i)
                {
                    int same = g.Ri(2);
                    TBOX rb = RandomBox(ref g, 0, 40);
                    TBOX b = same == 0 ? bw.BlobBox(i) : rb;
                    tw.blobs.Add(RectBlob(b));
                }
                StringBuilder t = new StringBuilder();
                bw.ProcessMatchedBlobs(tw, i => t.Append(N(i)).Append(','));
                L.Add(tag + " matched " + t);
                TWERD norm = new TWERD(tw);
                int xo = g.Range(0, 30);
                int yo = g.Range(0, 30);
                int sc = g.Range(1, 8);
                foreach (TBLOB? b in norm.blobs)
                {
                    b!.Normalize(null, null, null, (float)xo, (float)yo, sc / 2.0f, sc / 2.0f, 5.0f, 64.0f, false, null);
                }
                BoxWord from = BoxWord.CopyFromNormalized(norm);
                L.Add(tag + " fromnormalized " + BoxwordText(from));
                // ClipToOriginalWord with a word of fake blobs.
                C_BLOB_LIST blobs = new C_BLOB_LIST();
                C_BLOB_IT bit = new C_BLOB_IT(blobs);
                int nb = g.Range(0, 6);
                for (int i = 0; i < nb; ++i)
                {
                    TBOX b = RandomBox(ref g, -10, 90);
                    bit.AddAfterThenMove(C_BLOB.FakeBlob(b));
                }
                WERD word = new WERD(blobs, 1, null);
                BLOCK block = new BLOCK("b", true, 1, 5, 0, 0, 100, 100);
                int rot = g.Ri(4);
                int use_block = g.Ri(3);
                block.set_re_rotation(new FCOORD(kRotations[rot][0], kRotations[rot][1]));
                from.ClipToOriginalWord(use_block == 0 ? null : block, word);
                L.Add(tag + " clip " + N(rot) + " " + N(use_block) + " " + BoxwordText(from));
            }
        }
        output.Add("I boxword - - 0 0 0");
        S.Write(output);
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone: BlamerBundle ---------------------------------------------------------------

    // The bytes of a C string: everything before the first NUL byte.
    private static byte[] CStr(byte[] text)
    {
        int length = Array.IndexOf(text, (byte)0);
        return length < 0 ? text : text.AsSpan(0, length).ToArray();
    }

    private static string BlamerText(BlamerBundle b)
    {
        StringBuilder s = new StringBuilder();
        s.Append(b.IncorrectReason()).Append(" tc=").Append(B(b.truth_has_char_boxes_))
            .Append(B(b.segsearch_is_looking_for_blame_)).Append(B(b.best_choice_is_dict_and_top_choice_))
            .Append(" tol=").Append(N(b.norm_box_tolerance_));
        s.Append(" tw=").Append(BoxwordText(b.truth_word_)).Append(" nw=").Append(BoxwordText(b.norm_truth_word_));
        s.Append(" tt=");
        for (int i = 0; i < b.truth_text_.Count; ++i)
        {
            s.Append(i != 0 ? "," : "").Append(HexBytes(b.truth_text_[i]));
        }
        s.Append(" dbg=").Append(HexBytes(Latin1(b.debug_))).Append(" mis=").Append(HexBytes(Latin1(b.misadaption_debug_)));
        s.Append(" cols=").Append(IntsText(b.correct_segmentation_cols_)).Append(" rows=")
            .Append(IntsText(b.correct_segmentation_rows_));
        s.Append(" best=").Append(F(b.best_correctly_segmented_rating_));
        ulong lh = kBasis;
        for (int i = 0; b.lattice_data_ != null && i < b.lattice_size_; ++i)
        {
            Mix(ref lh, b.lattice_data_[i]);
        }
        s.Append(" lat=").Append(N(b.lattice_size_)).Append('/').Append(b.lattice_data_ != null ? Hex64(lh) : "null");
        s.Append(" has=").Append(B(b.HasDebugInfo())).Append(B(b.NoTruth())).Append(" ts=")
            .Append(HexBytes(b.TruthString())).Append(" csl=").Append(N(b.correct_segmentation_length()))
            .Append(" gsg=").Append(B(b.GuidedSegsearchStillGoing()));
        return s.ToString();
    }

    private static List<string> RunBlamer(UNICHARSET u, string lang, ulong seed)
    {
        List<string> output = new List<string>();
        Ctx c = new Ctx();
        c.u = u;
        c.g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0x5555UL) };
        c.g.Next();
        c.g.Next();
        Sections S = new Sections();
        List<string> L = S["blamer"];
        int span = Math.Min(u.size() - 3, 40);
        for (int scenario = 0; scenario < 24; ++scenario)
        {
            string tag = "s" + N(scenario);
            // The characters of the word: frequent characters of the unicharset.
            int nchars = c.g.Range(1, 3);
            List<byte[]> chars = new List<byte[]>();
            List<int> ids = new List<int>();
            List<byte> textBytes = new List<byte>();
            for (int i = 0; i < nchars; ++i)
            {
                int off = c.g.Ri(span);
                int cid = 3 + off;
                ids.Add(cid);
                byte[] chBytes = CStr(u.id_to_unichar(cid));
                chars.Add(chBytes);
                textBytes.AddRange(chBytes);
            }
            byte[] text = textBytes.ToArray();
            byte[] extra_char = CStr(u.id_to_unichar(3));
            BlamerBundle b = new BlamerBundle();
            L.Add(tag + " empty " + BlamerText(b));
            // Truth: a whole word (which fails for 3 letters upstream) or symbols with boxes.
            int mode = c.g.Ri(3);
            if (mode == 0)
            {
                try
                {
                    b.SetWordTruth(u, text, new TBOX(0, 0, 40, 20));
                    L.Add(tag + " wordtruth " + HexBytes(text) + " " + BlamerText(b));
                }
                catch (TessErrorException)
                {
                    L.Add(tag + " wordtruth " + HexBytes(text) + " exception");
                }
            }
            else
            {
                int x = 0;
                for (int i = 0; i < chars.Count; ++i)
                {
                    int w = c.g.Range(8, 16);
                    int gap = c.g.Range(0, 3);
                    b.SetSymbolTruth(u, chars[i], new TBOX((short)x, 0, (short)(x + w), 20));
                    x += w + gap;
                }
                if (mode == 2)
                {
                    // The same box twice: the char boxes flag drops.
                    b.SetSymbolTruth(u, extra_char, new TBOX((short)x, 0, (short)(x + 5), 20));
                    b.SetSymbolTruth(u, extra_char, new TBOX((short)x, 0, (short)(x + 5), 20));
                }
                L.Add(tag + " symboltruth " + BlamerText(b));
            }
            int rejected = c.g.Ri(8);
            if (rejected == 0)
            {
                b.SetRejectedTruth();
                L.Add(tag + " rejected " + BlamerText(b));
            }
            // The normalization.
            DENORM dn = new DENORM();
            int xs = c.g.Range(1, 8);
            dn.SetupNormalization(null, null, null, 5.0f, 7.0f, xs / 4.0f, xs / 4.0f, 3.0f, 64.0f);
            b.SetupNormTruthWord(dn);
            L.Add(tag + " norm " + BlamerText(b));
            // ChoiceIsCorrect.
            {
                WERD_CHOICE good = new WERD_CHOICE(text, u);
                byte[] wrong_text = new byte[text.Length + extra_char.Length];
                text.CopyTo(wrong_text, 0);
                extra_char.CopyTo(wrong_text, text.Length);
                WERD_CHOICE wrong = new WERD_CHOICE(wrong_text, u);
                L.Add(tag + " correct " + B(b.ChoiceIsCorrect(good)) + B(b.ChoiceIsCorrect(wrong)) +
                      B(b.ChoiceIsCorrect(null)));
            }
            // Split and join.
            {
                BlamerBundle b1 = new BlamerBundle();
                BlamerBundle b2 = new BlamerBundle();
                int w1r = b.norm_truth_word_.length() > 0 ? b.norm_truth_word_.BlobBox(0).right() : 5;
                int w2l = b.norm_truth_word_.length() > 1 ? b.norm_truth_word_.BlobBox(1).left() : 9;
                int jitter = c.g.Range(0, 3);
                b.SplitBundle(w1r + jitter, w2l - jitter, false, b1, b2);
                L.Add(tag + " split1 " + BlamerText(b1));
                L.Add(tag + " split2 " + BlamerText(b2));
                BlamerBundle joined = new BlamerBundle();
                joined.JoinBlames(b1, b2, false);
                L.Add(tag + " join " + BlamerText(joined));
                WERD_CHOICE ab = new WERD_CHOICE(text, u);
                b1.SetBlame(IncorrectResultReason.IRR_CLASSIFIER, "m1", null, false);
                b2.SetBlame(IncorrectResultReason.IRR_CHOPPER, "m2", ab, false);
                BlamerBundle joined2 = new BlamerBundle();
                joined2.JoinBlames(b1, b2, false);
                L.Add(tag + " join2 " + BlamerText(joined2));
                b2.SetBlame(IncorrectResultReason.IRR_CLASSIFIER, "m3", null, false);
                BlamerBundle joined3 = new BlamerBundle();
                joined3.JoinBlames(b1, b2, false);
                L.Add(tag + " join3 " + BlamerText(joined3));
            }
            // BlameClassifier.
            {
                BlamerBundle b3 = new BlamerBundle(b);
                L.Add(tag + " copy " + BlamerText(b3));
                if (b.norm_truth_word_.length() > 0)
                {
                    BLOB_CHOICE_LIST choices = new BLOB_CHOICE_LIST();
                    BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(choices);
                    int with_truth = c.g.Ri(3);
                    int id = ids[0];
                    BLOB_CHOICE bc = new BLOB_CHOICE(with_truth == 0 ? id : id + 1, 1.0f, -1.0f, 0, 0.0f, 0.0f, 0.0f,
                                                     with_truth == 1 ? BlobChoiceClassifier.BCC_ADAPTED_CLASSIFIER
                                                                     : BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
                    it.AddToEnd(bc);
                    if (with_truth == 1)
                    {
                        it.AddToEnd(new BLOB_CHOICE(id, 2.0f, -2.0f, 0, 0.0f, 0.0f, 0.0f,
                                                    BlobChoiceClassifier.BCC_STATIC_CLASSIFIER));
                    }
                    b3.BlameClassifier(u, b3.norm_truth_word_.BlobBox(0), choices, false);
                    L.Add(tag + " blameclassifier " + N(with_truth) + " " + BlamerText(b3));
                }
            }
            // The chopper blame and the language model blame on a word.
            {
                BlamerBundle b4 = new BlamerBundle(b);
                WERD_RES wr = new WERD_RES();
                wr.uch_set = u;
                TWERD chopped = new TWERD();
                int extra = c.g.Range(0, 3);
                int x = 0;
                for (int i = 0; i < chars.Count + extra; ++i)
                {
                    int w = c.g.Range(6, 14);
                    TBOX box = new TBOX((short)x, 0, (short)(x + w), 20);
                    chopped.blobs.Add(RectBlob(box));
                    x += w + 1;
                }
                wr.chopped_word = chopped;
                WERD_CHOICE best = new WERD_CHOICE(text, u);
                wr.best_choice = best;
                b4.SetChopperBlame(wr, false);
                L.Add(tag + " chopperblame " + BlamerText(b4));
                // Ratings for the language model blame.
                int n = (int)chopped.NumBlobs();
                wr.ratings = new MATRIX(n, 1);
                for (int i = 0; i < n; ++i)
                {
                    BLOB_CHOICE_LIST list = new BLOB_CHOICE_LIST();
                    BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(list);
                    int first_matches = c.g.Ri(3);
                    int id = i < (int)best.length() ? best.unichar_id((uint)i) : 3;
                    it.AddToEnd(new BLOB_CHOICE(first_matches == 0 ? id + 1 : id, 1.0f, -1.0f, 0, 0.0f, 0.0f, 0.0f,
                                                BlobChoiceClassifier.BCC_STATIC_CLASSIFIER));
                    it.AddToEnd(new BLOB_CHOICE(id, 2.0f, -2.0f, 0, 0.0f, 0.0f, 0.0f,
                                                BlobChoiceClassifier.BCC_STATIC_CLASSIFIER));
                    wr.ratings.put(i, i, list);
                }
                BlamerBundle b5 = new BlamerBundle(b);
                int valid = c.g.Ri(2);
                if ((int)best.length() <= n)
                {
                    b5.BlameClassifierOrLangModel(wr, u, valid == 0, false);
                    L.Add(tag + " blamelm " + N(valid) + " " + BlamerText(b5));
                }
                // The correct segmentation.
                BlamerBundle b6 = new BlamerBundle(b);
                b6.SetupCorrectSegmentation(chopped, false);
                L.Add(tag + " correctseg " + BlamerText(b6));
                L.Add(tag + " segneeded " + B(b6.GuidedSegsearchNeeded(best)) + B(b6.GuidedSegsearchNeeded(null)));
                // The segmentation search blame.
                {
                    BlamerBundle b7 = new BlamerBundle(b6);
                    b7.segsearch_is_looking_for_blame_ = true;
                    int branch = c.g.Ri(4);
                    if (branch == 0)
                    {
                        b7.set_best_choice_is_dict_and_top_choice(true);
                    }
                    else if (branch == 1)
                    {
                        b7.UpdateBestRating(0.5f);
                    }
                    else if (branch == 2)
                    {
                        b7.UpdateBestRating(5000.0f);
                    }
                    string dbg = "start";
                    b7.FinishSegSearch(best, false, ref dbg);
                    L.Add(tag + " finishseg " + N(branch) + " " + HexBytes(Latin1(dbg)) + " " + BlamerText(b7));
                    if (b6.correct_segmentation_length() > 0)
                    {
                        MATRIX_COORD coord = new MATRIX_COORD(b6.correct_segmentation_cols_[0], b6.correct_segmentation_rows_[0]);
                        L.Add(tag + " positioncorrect " + B(b6.MatrixPositionCorrect(0, coord)));
                    }
                }
                // LastChanceBlame on the word with and without a bundle.
                {
                    int how = c.g.Ri(4);
                    if (how != 0)
                    {
                        wr.blamer_bundle = new BlamerBundle(b);
                    }
                    if (how == 2)
                    {
                        wr.blamer_bundle!.SetRejectedTruth();
                    }
                    BlamerBundle.LastChanceBlame(false, wr);
                    L.Add(tag + " lastchance " + N(how) + " " + BlamerText(wr.blamer_bundle!));
                    // The misadaption debug and the lattice.
                    wr.blamer_bundle!.SetMisAdaptionDebug(best, false);
                    byte[] lattice = { 1, 2, 3, 4, 5, 6, 7 };
                    wr.blamer_bundle.set_lattice_data(lattice, 7);
                    L.Add(tag + " misadapt " + BlamerText(wr.blamer_bundle));
                    BlamerBundle copy_truth = new BlamerBundle();
                    copy_truth.CopyTruth(wr.blamer_bundle);
                    BlamerBundle copy_results = new BlamerBundle();
                    copy_results.CopyResults(wr.blamer_bundle);
                    wr.blamer_bundle.ClearResults();
                    L.Add(tag + " copytruth " + BlamerText(copy_truth));
                    L.Add(tag + " copyresults " + BlamerText(copy_results));
                    L.Add(tag + " cleared " + BlamerText(wr.blamer_bundle));
                    // SetupForRecognition sets up the blamer bundle through SetupBlamerBundle.
                    wr.denorm.SetupNormalization(null, null, null, 2.0f, 3.0f, 0.75f, 0.75f, 1.0f, 64.0f);
                    wr.SetupBlamerBundle();
                    L.Add(tag + " setupbundle " + BlamerText(wr.blamer_bundle));
                }
            }
        }
        {
            StringBuilder names = new StringBuilder();
            for (int i = 0; i < (int)IncorrectResultReason.IRR_NUM_REASONS; ++i)
            {
                names.Append(BlamerBundle.IncorrectReasonName((IncorrectResultReason)i)).Append(',');
            }
            L.Add("names " + names);
        }
        output.Add("I blamer " + lang + " 0 0 0");
        S.Write(output);
        output.Add("ENDIMAGE");
        return output;
    }
}
