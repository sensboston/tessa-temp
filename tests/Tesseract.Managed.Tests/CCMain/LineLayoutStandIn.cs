// The documented stand-in for the page layout stages that are not ported yet (BaselineDetect M3.10, make_single_word
// M3.13): see the header of IteratorsTestApi. Shared by the tests of the iterators and of the API; it lives in the
// tests and never in the library.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using Image = Tesseract.CCStruct.Image;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TessEngine = Tesseract.CCMain.Tesseract;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCMain;

internal static class LineLayoutStandIn
{
    private static float HexFloat(string bits) =>
        BitConverter.Int32BitsToSingle(int.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    // The page layout of PSM 13 with the baseline of the reference and make_single_word, see the header.
    internal static int Substitute(TessEngine Tess, BLOCK_LIST BlockList, List<string> ExpectedRows)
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
        // make_single_word(false, to_block->get_rows(), to_block->block->row_list()), with a row whose baseline
        // is the one of the reference.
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
            row.blob_list().Sort(Tesseract.Textord.Makerow.blob_x_order);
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
            int[] xstarts = segments == 0
                                ? new int[1]
                                : sp[1].Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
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
}
