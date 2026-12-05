// The Tesseract class, its initialization and recognition pass 1 (M2.10): the managed Tesseract (init_tesseract for
// OEM_LSTM_ONLY, SetBlackAndWhitelist, recog_all_words, classify_word_pass1, LSTMRecognizeWord, SearchWords) against
// the real upstream 5.5.5 TessBaseAPI (tests/native/tessclass/harness.cpp, written to tessclass-expected.txt by
// tools/reference/310-tessclass-reference.sh, dotproduct=generic).
//
// The cases are the line images of the recognize reference (fast and best models of eng, deu, ara and hin, plus the
// edge-case images), recognized as PSM 13 (raw line). For every case a fresh engine is made, as the harness makes a
// fresh TessBaseAPI. The managed side runs the steps of TessBaseAPI::Recognize that PSM 13 uses (the minimal driver
// RawLineApi below stands for the TessBaseApi of M2.12): Init, SetImage, Threshold, PrepareForPageseg, SegmentPage,
// PrepareForTessOCR, SetBlackAndWhitelist, PAGE_RES, recog_all_words. Compared, bit for bit:
//  - the parameters after Init (name and value of every parameter, once for every model), the languages loaded;
//  - the result of Init and of Recognize, and the number of words;
//  - every WERD_RES of the page: the word (box, flags, blobs with outlines), the text, the best and the raw choice
//    (unichar ids, ratings and certainties by bits, states, permuter), the boxes, the best state, the reject map,
//    the flags and the space certainty.
//
// The page layout of PSM 13 is made by TextordPage, whose stages BaselineDetect (M3.10) and make_single_word
// (M3.13) are not ported yet: until they are, RawLineApi.SegmentPage catches the NotImplementedException of the real
// SegmentPage and makes the same blocks from the stages that exist (find_components, make_single_row, a row with
// a flat baseline, one word with all the blobs as make_single_word makes it, cleanup_blocks,
// TransferDiacriticsToBlockGroups, compute_row_margins). Nothing that is dumped depends on the baseline (the harness
// does not dump x_height, caps_height, baseline_shift or the normalized boxes): for PSM 13 the line image is the
// whole image and the words come from the recognizer. When the real stages are ported the real SegmentPage runs and
// the substitute is not used.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using Image = Tesseract.CCStruct.Image;
using BLOCK_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK_RES>.Iterator;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using ROW_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW_RES>.Iterator;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TessEngine = Tesseract.CCMain.Tesseract;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCMain;

public sealed class TessClassReferenceTests
{
    private readonly ITestOutputHelper output;

    public TessClassReferenceTests(ITestOutputHelper output) => this.output = output;

    // ---- the minimal TessBaseAPI for PSM 13 -------------------------------------------------------------------

    // The steps of TessBaseAPI (baseapi.cpp: Init, SetPageSegMode, SetImage, Threshold, FindLines, Recognize) that
    // the recognition of a line image uses. It stands for the TessBaseApi of M2.12.
    private sealed class RawLineApi
    {
        private const int kMinCredibleResolution = 70;
        private const int kMaxCredibleResolution = 2400;

        internal readonly LstmParams Params = new LstmParams();
        internal readonly TessEngine Tess;
        private ImageThresholder? thresholder_;
        internal BLOCK_LIST BlockList = new BLOCK_LIST();
        internal PAGE_RES? PageRes;
        internal bool RealSegmentation;

        // The reference splits the Shirorekha of Devanagari for the page layout (ShiroRekhaSplitter), which the port
        // does not have: its real layout differs from the one of the reference for such cases (for example the
        // descenders of the row, which decide how PAGE_RES merges words). For them the substitute layout, with the
        // numbers of the rows from the reference, is used even though the real stages are ported.
        internal bool UseSubstituteLayout;

        // The numbers of the rows that the harness dumped (ROW rows): x_height, ascenders, descenders, body_size,
        // kern, space as the page layout of upstream made them (BaselineDetect, M3.10). They decide how
        // PAGE_RES makes the words (ROW_RES::ROW_RES uses the line height), so the substitute layout takes them
        // as input. Null when the real SegmentPage runs.
        internal List<string> ExpectedRows = new List<string>();

        internal RawLineApi()
        {
            Tess = new TessEngine(Params);
        }

        // TessBaseAPI::Init(datapath, language, OEM_LSTM_ONLY, nullptr, 0, vars, false) and
        // SIMDDetect::Update() as tesseract.cpp calls it after Init.
        internal int Init(string datapath, string language)
        {
            var mgr = new TessdataManager();
            int rc = Tess.init_tesseract(datapath, string.Empty, language, OcrEngineMode.OEM_LSTM_ONLY, null,
                                         new[] { "dotproduct" }, new[] { "generic" }, false, mgr);
            Params.UpdateDotProduct();
            return rc == 0 ? 0 : -1;
        }

        // Sets the Devanagari split strategies of the engine and its sub-languages to NO_SPLIT (the real splitter is
        // M3.14, see WithoutBlobFields). Returns true if a strategy was set.
        internal bool DisableDevanagariSplit()
        {
            bool any = false;
            var engines = new List<TessEngine> { Tess };
            engines.AddRange(Tess.sub_langs_);
            foreach (TessEngine t in engines)
            {
                if (t.pageseg_devanagari_split_strategy.Value != 0 || t.ocr_devanagari_split_strategy.Value != 0)
                {
                    t.pageseg_devanagari_split_strategy.SetValue(0);
                    t.ocr_devanagari_split_strategy.SetValue(0);
                    any = true;
                }
            }
            return any;
        }

        // TessBaseAPI::SetPageSegMode.
        internal void SetPageSegMode(PageSegMode mode)
        {
            Tess.tessedit_pageseg_mode.SetValue((int)mode);
        }

        // TessBaseAPI::SetImage(Pix *). The alpha channel branch of PNG input is not needed for the corpus.
        internal void SetImage(Pix pix)
        {
            thresholder_ = new ImageThresholder(Params);
            thresholder_.SetImage(pix);
            Tess.set_pix_original(new Image(thresholder_.GetPixRect()));
        }

        // TessBaseAPI::Threshold (the Otsu path, thresholding_method 0).
        private bool Threshold(out Pix? pix)
        {
            pix = null;
            thresholder_!.GetImageSizes(out _, out _, out int rect_width, out int rect_height, out _, out _);
            if (rect_width <= 0 || rect_height <= 0)
            {
                return false;
            }
            // Zero resolution messes up the algorithms, so make sure it is credible.
            int user_dpi = 0;
            Params.GetIntVariable("user_defined_dpi", out user_dpi);
            int y_res = thresholder_.GetScaledYResolution();
            if (user_dpi != 0)
            {
                thresholder_.SetSourceYResolution(user_dpi);
            }
            else if (y_res < kMinCredibleResolution || y_res > kMaxCredibleResolution)
            {
                thresholder_.SetSourceYResolution(kMinCredibleResolution);
            }
            Assert.Equal(0, Params.MemberParams.IntParams.First(p => p.NameStr() == "thresholding_method").Value);
            if (!thresholder_.ThresholdToPix(out pix))
            {
                return false;
            }
            if (!thresholder_.IsBinary())
            {
                Tess.set_pix_thresholds(new Image(thresholder_.GetPixRectThresholds()));
                Tess.set_pix_grey(new Image(thresholder_.GetPixRectGrey()));
            }
            else
            {
                Tess.set_pix_thresholds(null);
                Tess.set_pix_grey(null);
            }
            // Set the internal resolution that is used for layout parameters from the estimated resolution.
            int estimated_res = Math.Clamp(thresholder_.GetScaledEstimatedResolution(), kMinCredibleResolution,
                                           kMaxCredibleResolution);
            Tess.set_source_resolution(estimated_res);
            return true;
        }

        // TessBaseAPI::FindLines.
        private int FindLines()
        {
            if (thresholder_ == null || thresholder_.IsEmpty())
            {
                return -1;
            }
            if (!BlockList.Empty())
            {
                return 0;
            }
            if (Tess.pix_binary() == null)
            {
                if (!Threshold(out Pix? binary))
                {
                    return -1;
                }
                Tess.ClearPixBinary();
                Tess.pix_binary_ = new Image(binary);
            }

            Tess.PrepareForPageseg();

            if (SegmentPage() < 0)
            {
                return -1;
            }

            // If Devanagari is being recognized, we use different images for page seg and for OCR.
            Tess.PrepareForTessOCR(BlockList);
            return 0;
        }

        // Tesseract::SegmentPage, and for the stages that are not ported yet (see the header) the same blocks
        // from the stages that are.
        private int SegmentPage()
        {
            if (UseSubstituteLayout)
            {
                BlockList = new BLOCK_LIST();
                return SubstituteSegmentPage();
            }
            try
            {
                int rc = Tess.SegmentPage(string.Empty, BlockList, null, null);
                RealSegmentation = true;
                return rc;
            }
            catch (NotImplementedException e) when (e.Message.Contains("M3.10") || e.Message.Contains("M3.13"))
            {
                BlockList = new BLOCK_LIST();
                return SubstituteSegmentPage();
            }
        }

        // The page layout of PSM 13 with a flat baseline and make_single_word, see the header.
        private int SubstituteSegmentPage()
        {
            int width = Tess.pix_binary()!.Pix!.Width;
            int height = Tess.pix_binary()!.Pix!.Height;
            var block_it = new BLOCK_IT(BlockList);
            var block = new BLOCK(string.Empty, true, 0, 0, 0, 0, (short)width, (short)height);
            block.set_right_to_left(Tess.right_to_left());
            block_it.AddToEnd(block);
            var diacritic_blobs = new BLOBNBOX_LIST();
            var to_blocks = new TO_BLOCK_LIST();
            Tess.deskew_ = new FCOORD(1.0f, 0.0f);
            Tess.reskew_ = new FCOORD(1.0f, 0.0f);
            Tess.textord_.find_components(Tess.pix_binary_!, BlockList, to_blocks);
            var it = new TO_BLOCK_IT(to_blocks);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                it.Data().ComputeEdgeOffsets(Tess.pix_thresholds_, Tess.pix_grey_);
            }
            var to_block_it = new TO_BLOCK_IT(to_blocks);
            TO_BLOCK to_block = to_block_it.Data();
            Tess.gradient_ = Tess.textord_.makerow.make_single_row(false, to_block, to_blocks);
            // make_single_word(false, to_block->get_rows(), to_block->block->row_list()), with a row whose
            // baseline is flat.
            var to_row_it = new TO_ROW_IT(to_block.get_rows());
            var row_it = new ROW_IT(to_block.block!.row_list());
            int row_index = 0;
            for (to_row_it.MarkCyclePt(); !to_row_it.CycledList(); to_row_it.Forward())
            {
                TO_ROW row = to_row_it.Data();
                // The numbers of the row from the reference (zero for a row that the reference does not have).
                float x_height = 0.0f;
                float ascenders = 0.0f;
                float descenders = 0.0f;
                float body_size = 0.0f;
                short kern = 0;
                short space = 0;
                string spline = "0/-/-";
                if (row_index < ExpectedRows.Count)
                {
                    string[] rowFields = ExpectedRows[row_index].Split('\t');
                    string[] v = rowFields[3].Split(',');
                    spline = rowFields[4];
                    x_height = HexFloat(v[0]);
                    ascenders = HexFloat(v[1]);
                    descenders = HexFloat(v[2]);
                    body_size = HexFloat(v[3]);
                    kern = short.Parse(v[4], CultureInfo.InvariantCulture);
                    space = short.Parse(v[5], CultureInfo.InvariantCulture);
                }
                ++row_index;
                var cblobs = new C_BLOB_LIST();
                var cblob_it = new C_BLOB_IT(cblobs);
                // BaselineBlock::BaselineBlock sorts the blobs of every row once more (baselinedetect.cpp).
                row.blob_list().Sort(Makerow.blob_x_order);
                var box_it = new BLOBNBOX_IT(row.blob_list());
                for (; !box_it.Empty(); box_it.Forward())
                {
                    BLOBNBOX bblob = box_it.Extract()!;
                    if (bblob.joined_to_prev())
                    {
                        C_BLOB? cblob = bblob.remove_cblob();
                        if (cblob != null)
                        {
                            var cout_it = new C_OUTLINE_IT(cblob_it.Data().out_list());
                            cout_it.MoveToLast();
                            cout_it.AddListAfter(cblob.out_list());
                        }
                    }
                    else
                    {
                        C_BLOB? cblob = bblob.remove_cblob();
                        if (cblob != null)
                        {
                            cblob_it.AddAfterThenMove(cblob);
                        }
                    }
                }
                string[] sp = spline.Split('/');
                int segments = int.Parse(sp[0], CultureInfo.InvariantCulture);
                int[] xstarts = segments == 0 ? new int[1] : sp[1].Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                double[] coeffs = new double[3 * segments];
                for (int q = 0; q < segments; ++q)
                {
                    string[] abc = sp[2].Split(',')[q].Split(':');
                    coeffs[3 * q] = BitConverter.Int64BitsToDouble(long.Parse(abc[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    coeffs[3 * q + 1] = HexFloat(abc[1]);
                    coeffs[3 * q + 2] = HexFloat(abc[2]);
                }
                ROW real_row = new ROW(segments, xstarts, coeffs, x_height, ascenders, descenders, kern, space);
                real_row.set_body_size(body_size);
                var word_it = new WERD_IT(real_row.word_list());
                var word = new WERD(cblobs, 0, null);
                word.set_flag(WERD_FLAGS.W_BOL, true);
                word.set_flag(WERD_FLAGS.W_EOL, true);
                word.set_flag(WERD_FLAGS.W_DONT_CHOP, false);
                word_it.AddAfterThenMove(word);
                real_row.recalc_bounding_box();
                row_it.AddAfterThenMove(real_row);
            }
            // Remove empties.
            Tess.textord_.cleanup_blocks(false, BlockList);
            Tess.textord_.TransferDiacriticsToBlockGroups(diacritic_blobs, BlockList);
            var b_it = new BLOCK_IT(BlockList);
            for (b_it.MarkCyclePt(); !b_it.CycledList(); b_it.Forward())
            {
                b_it.Data().compute_row_margins();
            }
            return 0;
        }

        // TessBaseAPI::Recognize, the part that PSM 13 takes.
        internal int Recognize()
        {
            if (Tess.unicharset.size() <= 3)
            {
                return -1;
            }
            Tess.set_auto_columns_used(0);
            if (FindLines() != 0)
            {
                return -1;
            }
            if (BlockList.Empty())
            {
                PageRes = new PAGE_RES(false, BlockList, Tess.prev_word_best_choice_);
                return 0; // Empty page.
            }

            Tess.SetBlackAndWhitelist();
            PageRes = new PAGE_RES(Tess.AnyLSTMLang(), BlockList, Tess.prev_word_best_choice_);

            // Now run the main recognition. (DetectParagraphs(true) follows upstream: paragraph detection is
            // not part of M2.10 and changes no WERD_RES.)
            return Tess.recog_all_words(PageRes, null, null, null, 0) ? 0 : -1;
        }
    }

    // ---- the dumps, mirrored from the harness (DumpWord and what it calls) ---------------------------

    private sealed class Fnv
    {
        internal ulong Hash = 14695981039346656037UL;

        internal void Byte(byte b)
        {
            Hash ^= b;
            Hash *= 1099511628211UL;
        }

        internal void U32(uint v)
        {
            for (int i = 0; i < 4; ++i)
            {
                Byte((byte)(v >> (8 * i)));
            }
        }

        internal void I32(int v) => U32(unchecked((uint)v));

        internal string Hash16() => Hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string B(bool v) => v ? "1" : "0";

    private static float HexFloat(string bits) =>
        BitConverter.Int32BitsToSingle(int.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    // harness.cpp: the ROW rows. The numbers that the layout gives the row, then the margins and the number of
    // words that come out of the page.
    private static List<string> DumpRows(string id, PAGE_RES? page_res)
    {
        var lines = new List<string>();
        if (page_res == null)
        {
            return lines;
        }
        int row_index = 0;
        var block_it = new BLOCK_RES_IT(page_res.block_res_list);
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            var row_it = new ROW_RES_IT(block_it.Data().row_res_list);
            for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
            {
                ROW row = row_it.Data().row!;
                lines.Add("ROW\t" + id + "\t" + N(row_index++) + "\t" + Bits(row.x_height()) + "," +
                          Bits(row.ascenders()) + "," + Bits(row.descenders()) + "," + Bits(row.body_size()) + "," +
                          N(row.kern()) + "," + N(row.space()) + "," + N(row.lmargin()) + "," + N(row.rmargin()) + "," +
                          N(row.word_list().Length()));
            }
        }
        return lines;
    }

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Hex(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "-";
        }
        var text = new StringBuilder();
        foreach (byte b in bytes)
        {
            text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private static string IntList(IReadOnlyList<int> values) =>
        values.Count == 0 ? "-" : string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private static string BoxText(TBOX b) =>
        N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());

    private static string RejText(REJ r)
    {
        var s = new StringBuilder();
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
        var s = new StringBuilder();
        s.Append("len=").Append(N(c.length())).Append(" r=").Append(Bits(c.rating())).Append(" c=")
            .Append(Bits(c.certainty())).Append(" p=").Append(N(c.permuter())).Append(" af=")
            .Append(Bits(c.adjust_factor())).Append(" da=").Append(c.dangerous_ambig_found() ? "1" : "0")
            .Append(" so=").Append(c.unichars_in_script_order() ? "1" : "0").Append(" xh=")
            .Append(Bits(c.min_x_height())).Append(',').Append(Bits(c.max_x_height())).Append(" ids=");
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
            s.Append(i != 0 ? "," : "").Append(Bits(c.certainty(i)));
        }
        s.Append(" sp=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N((int)c.BlobPosition(i)));
        }
        s.Append(" u=").Append(Hex(c.unichar_string()));
        return s.ToString();
    }

    private static string BoxWordText(BoxWord? b)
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

    private static string BlobsText(C_BLOB_LIST list)
    {
        var s = new StringBuilder();
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            C_BLOB blob = it.Data();
            s.Append(';').Append(BoxText(blob.bounding_box())).Append('/').Append(N(blob.out_list().Length()));
            C_OUTLINE_IT oit = new C_OUTLINE_IT(blob.out_list());
            for (oit.MarkCyclePt(); !oit.CycledList(); oit.Forward())
            {
                C_OUTLINE o = oit.Data();
                var f = new Fnv();
                for (int i = 0; i < o.pathlength(); ++i)
                {
                    f.I32(o.step_dir(i).get_dir());
                }
                s.Append('{').Append(BoxText(o.bounding_box())).Append(',').Append(N(o.start_pos().x())).Append(',')
                    .Append(N(o.start_pos().y())).Append(',').Append(N(o.pathlength())).Append(',')
                    .Append(N(o.area())).Append(',').Append(N(o.child().Length())).Append(',').Append(f.Hash16())
                    .Append('}');
            }
        }
        return s.Length == 0 ? "-" : s.ToString(1, s.Length - 1);
    }

    private static string WordText(WERD? w)
    {
        if (w == null)
        {
            return "null";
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
               N(w.cblob_list().Length()) + " " + N(w.rej_cblob_list().Length()) + " " +
               Hex(Encoding.Latin1.GetBytes(w.text())) + " " + BlobsText(w.cblob_list()) + " " +
               BlobsText(w.rej_cblob_list());
    }

    // harness.cpp: DumpWord.
    private static string DumpWord(string id, int k, WERD_RES r)
    {
        var s = new StringBuilder();
        s.Append("word=").Append(WordText(r.word));
        s.Append(" text=").Append(r.best_choice != null ? Hex(r.best_choice.unichar_string()) : "null");
        s.Append(" best=").Append(ChoiceText(r.best_choice));
        s.Append(" raw=").Append(ChoiceText(r.raw_choice));
        s.Append(" cooked=").Append(N(r.best_choices.Length()));
        s.Append(" box=").Append(BoxWordText(r.box_word));
        s.Append(" bs=").Append(IntList(r.best_state));
        s.Append(" rej=").Append(RejmapText(r.reject_map));
        s.Append(" fl=").Append(B(r.tess_failed)).Append(B(r.tess_accepted)).Append(B(r.tess_would_adapt))
            .Append(B(r.done)).Append(B(r.small_caps)).Append(B(r.underlined)).Append(B(r.odd_size))
            .Append(B(r.budget_skipped)).Append(B(r.guessed_x_ht)).Append(B(r.guessed_caps_ht))
            .Append(B(r.combination)).Append(B(r.part_of_combo)).Append(B(r.reject_spaces));
        s.Append(" cr=").Append(N((int)r.unlv_crunch_mode)).Append(" lead=").Append(r.leading_space ? "1" : "0")
            .Append(" end=").Append(N(r.end));
        s.Append(" h=").Append(Bits(r.space_certainty));
        s.Append(" lang=").Append(r.tesseract != null
                                      ? Hex(Encoding.UTF8.GetBytes(((TessEngine)r.tesseract).lang))
                                      : "null");
        return "WORD\t" + id + "\t" + N(k) + "\t" + s;
    }

    // ---- the reference ----------------------------------------------------------------------------------

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class Expected
    {
        // "quality\tlang" -> the INIT row, the PV rows.
        internal readonly Dictionary<string, string> Init = new Dictionary<string, string>();
        internal readonly Dictionary<string, List<(string Name, string Value)>> Params =
            new Dictionary<string, List<(string, string)>>();
        internal readonly Dictionary<string, string> ParamsEnd = new Dictionary<string, string>();

        // case id -> the RUN row and the WORD rows.
        internal readonly Dictionary<string, string> Run = new Dictionary<string, string>();
        internal readonly Dictionary<string, List<string>> Words = new Dictionary<string, List<string>>();
        internal readonly Dictionary<string, List<string>> Rows = new Dictionary<string, List<string>>();
        internal int Done;
    }

    private static Expected ParseExpected(string path)
    {
        var expected = new Expected();
        string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
        Assert.True(lines.Length > 2 && lines[0] == "HARNESS\ttessclass\t1", "Bad header of " + path);
        for (int i = 1; i < lines.Length; ++i)
        {
            string[] f = lines[i].Split('\t');
            switch (f[0])
            {
                case "INIT":
                    expected.Init[f[1] + "\t" + f[2]] = string.Join("\t", f.Skip(3));
                    break;
                case "PV":
                {
                    string key = f[1] + "\t" + f[2];
                    if (!expected.Params.TryGetValue(key, out List<(string, string)>? list))
                    {
                        list = new List<(string, string)>();
                        expected.Params[key] = list;
                    }
                    list.Add((f[3], f[4]));
                    break;
                }
                case "PVEND":
                    expected.ParamsEnd[f[1] + "\t" + f[2]] = f[3];
                    break;
                case "RUN":
                    expected.Run[f[1]] = lines[i];
                    expected.Words[f[1]] = new List<string>();
                    expected.Rows[f[1]] = new List<string>();
                    break;
                case "ROW":
                    expected.Rows[f[1]].Add(lines[i]);
                    break;
                case "WORD":
                    expected.Words[f[1]].Add(lines[i]);
                    break;
                case "DONE":
                    expected.Done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    break;
            }
        }
        Assert.True(expected.Done > 0, "The reference has no DONE row: the harness did not finish.");
        return expected;
    }

    private static List<CaseRow> ReadCases(string path)
    {
        var cases = new List<CaseRow>();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] f = line.Split('\t');
            if (f.Length < 4 || f[0] == "id")
            {
                continue;
            }
            cases.Add(new CaseRow { Id = f[0], Quality = f[1], Lang = f[2], Image = f[3] });
        }
        return cases;
    }

    private static string Shorten(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;

    // The parameters after Init as the harness dumps them: the name and the hex of the value of every line of
    // PrintVariables.
    private static List<(string Name, string Value)> ParamRows(LstmParams p)
    {
        var rows = new List<(string, string)>();
        string text = p.PrintVariables();
        foreach (string line in text.Split('\n'))
        {
            if (line.Length == 0)
            {
                continue;
            }
            string[] f = line.Split('\t');
            string value = f.Length > 1 ? f[1] : string.Empty;
            rows.Add((f[0], Hex(Encoding.UTF8.GetBytes(value))));
        }
        return rows;
    }

    private sealed class Totals
    {
        internal int Cases;
        internal int Words;
        internal int Lines;
        internal int Params;
        internal int SplitCases;
        internal readonly List<string> Failures = new List<string>();
    }

    private bool TryGetEnvironment(out string reference, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_TESSCLASS_REFERENCE") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_TESSCLASS_REFERENCE and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The tessclass reference or the corpus is not available; the check is skipped locally.");
            return false;
        }
        return true;
    }

    private static string ExpectedPath(string reference)
    {
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_TESSCLASS_EXPECTED");
        string path = string.IsNullOrWhiteSpace(expectedFile) ? Path.Combine(reference, "tessclass-expected.txt") : expectedFile;
        Assert.True(File.Exists(path), "Missing " + path);
        return path;
    }

    private static string DataPath(string corpus, string quality) =>
        Path.Combine(corpus, "models", "tessdata_" + quality);

    // Init of a case and the comparison of the parameters and the languages, once for every model.
    private static void CompareInit(Totals totals, Expected expected, CaseRow c, RawLineApi api, int rc,
                                    HashSet<string> compared)
    {
        string key = c.Quality + "\t" + c.Lang;
        if (!compared.Add(key))
        {
            return;
        }
        Assert.True(expected.Init.TryGetValue(key, out string? initRow), key + ": no INIT row in the reference");
        var langs = new List<string> { api.Tess.lang };
        foreach (TessEngine sub in api.Tess.sub_langs_)
        {
            langs.Add(sub.lang);
        }
        string actual = N(rc) + "\t" + N(api.Tess.num_sub_langs()) + "\t" + string.Join(",", langs) + "\t" +
                        (api.Tess.lstm_recognizer_ != null ? "1" : "0");
        if (initRow != actual)
        {
            totals.Failures.Add(key + " init: expected " + initRow + " but got " + actual);
        }
        List<(string Name, string Value)> want = expected.Params[key];
        List<(string Name, string Value)> got = ParamRows(api.Params);
        totals.Params += got.Count;
        if (want.Count != got.Count || N(want.Count) != expected.ParamsEnd[key])
        {
            totals.Failures.Add(key + " params: " + want.Count + " expected but " + got.Count + " found");
        }
        for (int i = 0; i < Math.Min(want.Count, got.Count); ++i)
        {
            if (want[i] != got[i])
            {
                totals.Failures.Add(key + " parameter " + want[i].Name + " (position " + i + "): expected " +
                                    Shorten(want[i].Value) + " but got " + got[i].Name + " = " + Shorten(got[i].Value));
                break;
            }
        }
    }

    // For the models with a Devanagari split strategy (hin): the page layout of upstream splits the shiro rekha off
    // the image and later re-extracts the blobs from the original image (ShiroRekhaSplitter, M3.14). The managed
    // layout runs without the split, so the word (its blobs) and the boxes made from its blobs are not compared;
    // the text, the choices, the reject map, the flags and the certainties are.
    private static string WithoutBlobFields(string line)
    {
        string s = System.Text.RegularExpressions.Regex.Replace(line, "word=.*? text=", "text=");
        return System.Text.RegularExpressions.Regex.Replace(s, " box=[^ ]* bs=", " bs=");
    }

    private void Run(Func<CaseRow, bool> filter, bool paramsOnly)
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        Expected expected = ParseExpected(ExpectedPath(reference));
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        Assert.Equal(expected.Done, cases.Count);
        var totals = new Totals();
        var compared = new HashSet<string>();
        bool realSegmentation = false;
        foreach (CaseRow c in cases)
        {
            if (!filter(c) || (Environment.GetEnvironmentVariable("TESS_TESSCLASS_ONLY") is { Length: > 0 } only && c.Id != only))
            {
                continue;
            }
            if (paramsOnly && compared.Contains(c.Quality + "\t" + c.Lang))
            {
                continue;
            }
            string label = c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image;
            ++totals.Cases;
            var api = new RawLineApi();
            int rc = api.Init(DataPath(corpus, c.Quality), c.Lang);
            CompareInit(totals, expected, c, api, rc, compared);
            if (paramsOnly)
            {
                continue;
            }
            Assert.True(expected.Run.TryGetValue(c.Id, out string? runRow), label + ": no RUN row in the reference");
            var actualLines = new List<string>();
            var actualRows = new List<string>();
            int recognizeRc = -1;
            bool devanagariSplit = rc == 0 && api.DisableDevanagariSplit();
            if (devanagariSplit)
            {
                ++totals.SplitCases;
            }
            if (rc == 0)
            {
                api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
                string imagePath = Path.Combine(reference, "images", c.Image);
                Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
                api.SetImage(Pix.Read(imagePath));
                api.ExpectedRows = expected.Rows[c.Id];
                api.UseSubstituteLayout = devanagariSplit;
                recognizeRc = api.Recognize();
                realSegmentation |= api.RealSegmentation;
                actualRows = DumpRows(c.Id, api.PageRes);
                int k = 0;
                if (api.PageRes != null)
                {
                    var it = new PAGE_RES_IT(api.PageRes);
                    for (it.restart_page(); it.word() != null; it.forward())
                    {
                        actualLines.Add(DumpWord(c.Id, k++, it.word()!));
                    }
                }
            }
            string actualRun = "RUN\t" + c.Id + "\t" + N(rc) + "\t" + N(recognizeRc) + "\t" + N(actualLines.Count);
            if (runRow != actualRun)
            {
                totals.Failures.Add(label + ": expected " + runRow + " but got " + actualRun);
                continue;
            }
            if (Environment.GetEnvironmentVariable("TESS_TESSCLASS_DUMP") is { Length: > 0 } dumpPath)
            {
                File.AppendAllLines(dumpPath, actualLines);
            }
            totals.Words += actualLines.Count;
            totals.Lines += actualLines.Count + 1;
            if (!devanagariSplit && !expected.Rows[c.Id].Select(r => string.Join("\t", r.Split('\t').Take(4))).SequenceEqual(actualRows))
            {
                totals.Failures.Add(label + ": rows differ: expected " + string.Join(" | ", expected.Rows[c.Id]) +
                                    " but got " + string.Join(" | ", actualRows));
                continue;
            }
            List<string> expectedLines = expected.Words[c.Id];
            for (int i = 0; i < Math.Min(expectedLines.Count, actualLines.Count); ++i)
            {
                string want = devanagariSplit ? WithoutBlobFields(expectedLines[i]) : expectedLines[i];
                string got = devanagariSplit ? WithoutBlobFields(actualLines[i]) : actualLines[i];
                if (want != got)
                {
                    int at = 0;
                    while (at < want.Length && at < got.Length && want[at] == got[at])
                    {
                        ++at;
                    }
                    int from = Math.Max(0, at - 60);
                    string detail = " (at " + at + ": expected ..." + want.Substring(from, Math.Min(160, want.Length - from)) +
                                    " but got ..." + got.Substring(from, Math.Min(160, got.Length - from)) + ")";
                    totals.Failures.Add(label + ": word " + i + " differs" + detail);
                    break;
                }
            }
        }
        output.WriteLine(totals.Cases + " cases, " + totals.Words + " words (" + totals.Lines + " rows), " +
                         compared.Count + " models with " + totals.Params + " parameters compared bit for bit, " + totals.SplitCases + " cases without the blob fields (Devanagari split); real " +
                         "SegmentPage used: " + realSegmentation);
        foreach (string failure in totals.Failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        Assert.True(totals.Cases > 0);
    }

    [Fact]
    public void ParametersAfterInitMatchNative()
    {
        Run(_ => true, true);
    }

    [Fact]
    public void LineImagesMatchNativeWords()
    {
        Run(c => !c.Image.StartsWith("edge_", StringComparison.Ordinal), false);
    }

    [Fact]
    public void EdgeCasesMatchNativeWords()
    {
        Run(c => c.Image.StartsWith("edge_", StringComparison.Ordinal), false);
    }
}
