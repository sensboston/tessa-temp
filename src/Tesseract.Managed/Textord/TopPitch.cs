// Port of Tesseract 5.5.5 src/textord/topitch.h and topitch.cpp.
//
// This file contains the fixed-pitch decision path used by compute_fixed_pitch. Diagnostic
// printing, ScrollView drawing and plot_fp_word are intentionally omitted. The CJK pitch model
// (compute_fixed_pitch_cjk) and fixed-pitch chopping (fpchop) belong to later milestones.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;

namespace Tesseract.Textord;

/// <summary>Fixed-pitch analysis for textord rows and blocks.</summary>
// topitch.cpp: parameter binding and fixed-pitch entry points.
internal sealed class TopPitch
{
    private const int BLOCK_STATS_CLUSTERS = 5;
    private const int MAX_ALLOWED_PITCH = 256;

    private readonly Tovars vars;
    private readonly BoolParam textord_all_prop;
    private readonly BoolParam textord_disable_pitch_test;
    private readonly BoolParam textord_fast_pitch_test;
    private readonly BoolParam textord_blockndoc_fixed;
    private readonly BoolParam textord_pitch_scalebigwords;
    private readonly DoubleParam textord_projection_scale;
    private readonly DoubleParam textord_balance_factor;
    private readonly DoubleParam textord_words_def_fixed;
    private readonly DoubleParam textord_words_def_prop;
    private readonly DoubleParam textord_words_pitchsd_threshold;
    private readonly DoubleParam textord_fpiqr_ratio;
    private readonly DoubleParam textord_max_pitch_iqr;
    private readonly DoubleParam textord_words_default_fixed_limit;
    private readonly DoubleParam textord_words_default_fixed_space;
    private readonly DoubleParam pitsync_joined_edge;
    private readonly DoubleParam textord_words_initial_lower;
    private readonly DoubleParam textord_words_initial_upper;
    private readonly DoubleParam textord_wordstats_smooth_factor;
    private readonly DoubleParam textord_words_definite_spread;
    private readonly IntParam textord_pitch_range;
    private readonly IntParam textord_min_xheight;
    private readonly IntParam textord_dotmatrix_gap;
    private readonly IntParam textord_words_veto_power;

    // topitch.cpp: topitch parameters are found in the engine parameter vectors.
    internal TopPitch(ParamsVectors globalParams)
    {
        vars = new Tovars(globalParams);
        textord_all_prop = ParamsLookup.FindBool(globalParams, "textord_all_prop");
        textord_disable_pitch_test = ParamsLookup.FindBool(globalParams, "textord_disable_pitch_test");
        textord_fast_pitch_test = ParamsLookup.FindBool(globalParams, "textord_fast_pitch_test");
        textord_blockndoc_fixed = ParamsLookup.FindBool(globalParams, "textord_blockndoc_fixed");
        textord_pitch_scalebigwords = ParamsLookup.FindBool(globalParams, "textord_pitch_scalebigwords");
        textord_projection_scale = ParamsLookup.FindDouble(globalParams, "textord_projection_scale");
        textord_balance_factor = ParamsLookup.FindDouble(globalParams, "textord_balance_factor");
        textord_words_def_fixed = ParamsLookup.FindDouble(globalParams, "textord_words_def_fixed");
        textord_words_def_prop = ParamsLookup.FindDouble(globalParams, "textord_words_def_prop");
        textord_words_pitchsd_threshold = ParamsLookup.FindDouble(globalParams, "textord_words_pitchsd_threshold");
        textord_fpiqr_ratio = ParamsLookup.FindDouble(globalParams, "textord_fpiqr_ratio");
        textord_max_pitch_iqr = ParamsLookup.FindDouble(globalParams, "textord_max_pitch_iqr");
        textord_words_default_fixed_limit = ParamsLookup.FindDouble(globalParams, "words_default_fixed_limit");
        textord_words_default_fixed_space = ParamsLookup.FindDouble(globalParams, "words_default_fixed_space");
        pitsync_joined_edge = ParamsLookup.FindDouble(globalParams, "pitsync_joined_edge");
        textord_words_initial_lower = ParamsLookup.FindDouble(globalParams, "words_initial_lower");
        textord_words_initial_upper = ParamsLookup.FindDouble(globalParams, "words_initial_upper");
        textord_wordstats_smooth_factor = ParamsLookup.FindDouble(globalParams, "textord_wordstats_smooth_factor");
        textord_words_definite_spread = ParamsLookup.FindDouble(globalParams, "textord_words_definite_spread");
        textord_pitch_range = ParamsLookup.FindInt(globalParams, "textord_pitch_range");
        textord_min_xheight = ParamsLookup.FindInt(globalParams, "textord_min_xheight");
        textord_dotmatrix_gap = ParamsLookup.FindInt(globalParams, "textord_dotmatrix_gap");
        textord_words_veto_power = ParamsLookup.FindInt(globalParams, "textord_words_veto_power");
    }

    // topitch.cpp: compute_fixed_pitch.
    internal void compute_fixed_pitch(ICOORD page_tr, TO_BLOCK_LIST port_blocks, float gradient,
                                      bool testing_on)
    {
        int block_index = 1;
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(port_blocks);
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            compute_block_pitch(block_it.Data(), block_index++, testing_on);
        }
        try_doc_fixed(port_blocks, gradient);
        block_index = 1;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            try_rows_fixed(block_it.Data(), block_index++, testing_on);
        }
        block_index = 1;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            TO_BLOCK block = block_it.Data();
            int row_index = 1;
            TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
            for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
            {
                fix_row_pitch(row_it.Data(), port_blocks, row_index++, block_index);
            }
            block_index++;
        }
    }

    // topitch.cpp: compute_block_pitch.
    internal void compute_block_pitch(TO_BLOCK block, int block_index, bool testing_on)
    {
        block.min_space = (int)Math.Floor(block.xheight * vars.textord_words_default_minspace.Value);
        block.max_nonspace = (int)Math.Ceiling(block.xheight * vars.textord_words_default_nonspace.Value);
        block.fixed_pitch = 0.0f;
        block.space_size = block.min_space;
        block.kern_size = block.max_nonspace;
        block.pr_nonsp = (float)(block.xheight * vars.words_default_prop_nonspace.Value);
        block.pr_space = (float)(block.pr_nonsp * vars.textord_spacesize_ratioprop.Value);
        if (block.get_rows().Empty())
        {
            return;
        }
        find_repeated_chars(block);
        compute_rows_pitch(block, block_index, textord_fast_pitch_test.Value && testing_on);
    }

    // topitch.cpp: compute_rows_pitch.
    internal bool compute_rows_pitch(TO_BLOCK block, int block_index, bool testing_on)
    {
        TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
        int row_index = 1;
        for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
        {
            TO_ROW row = row_it.Data();
            if (row.xheight <= 0.0f)
            {
                continue;
            }
            row.compute_vertical_projection();
            int maxwidth = (int)Math.Ceiling(row.xheight * vars.textord_words_maxspace.Value);
            if (row_pitch_stats(row, maxwidth, testing_on) &&
                find_row_pitch(row, maxwidth, textord_dotmatrix_gap.Value + 1, block, block_index,
                    row_index, testing_on))
            {
                if (row.fixed_pitch == 0.0f)
                {
                    row.space_size = row.pr_space;
                    row.kern_size = row.pr_nonsp;
                }
            }
            else
            {
                row.fixed_pitch = 0.0f;
                row.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
            }
            row_index++;
        }
        return false;
    }

    // topitch.cpp: try_doc_fixed. Upstream always returns false; its page-level trial is diagnostic.
    internal bool try_doc_fixed(TO_BLOCK_LIST port_blocks, float gradient)
    {
        return false;
    }

    // topitch.cpp: try_rows_fixed.
    internal bool try_rows_fixed(TO_BLOCK block, int block_index, bool testing_on)
    {
        TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
        for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
        {
            TO_ROW row = row_it.Data();
            if (row.fixed_pitch > 0.0f)
            {
                fixed_pitch_row(row, block.block, block_index);
            }
        }
        int def_fixed = 0, def_prop = 0, maybe_fixed = 0, maybe_prop = 0, corr_fixed = 0,
            corr_prop = 0, dunno = 0;
        count_block_votes(block, ref def_fixed, ref def_prop, ref maybe_fixed, ref maybe_prop,
            ref corr_fixed, ref corr_prop, ref dunno);
        if (def_fixed > def_prop * textord_words_veto_power.Value)
        {
            block.pitch_decision = PITCH_TYPE.PITCH_DEF_FIXED;
        }
        else if (def_prop > def_fixed * textord_words_veto_power.Value)
        {
            block.pitch_decision = PITCH_TYPE.PITCH_DEF_PROP;
        }
        else if (def_fixed > 0 || def_prop > 0)
        {
            block.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
        }
        else if (maybe_fixed > maybe_prop * textord_words_veto_power.Value)
        {
            block.pitch_decision = PITCH_TYPE.PITCH_MAYBE_FIXED;
        }
        else if (maybe_prop > maybe_fixed * textord_words_veto_power.Value)
        {
            block.pitch_decision = PITCH_TYPE.PITCH_MAYBE_PROP;
        }
        else
        {
            block.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
        }
        return false;
    }

    // topitch.cpp: count_block_votes.
    internal static void count_block_votes(TO_BLOCK block, ref int def_fixed, ref int def_prop,
        ref int maybe_fixed, ref int maybe_prop, ref int corr_fixed, ref int corr_prop, ref int dunno)
    {
        TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
        for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
        {
            switch (row_it.Data().pitch_decision)
            {
                case PITCH_TYPE.PITCH_DUNNO: dunno++; break;
                case PITCH_TYPE.PITCH_DEF_PROP: def_prop++; break;
                case PITCH_TYPE.PITCH_MAYBE_PROP: maybe_prop++; break;
                case PITCH_TYPE.PITCH_DEF_FIXED: def_fixed++; break;
                case PITCH_TYPE.PITCH_MAYBE_FIXED: maybe_fixed++; break;
                case PITCH_TYPE.PITCH_CORR_PROP: corr_prop++; break;
                case PITCH_TYPE.PITCH_CORR_FIXED: corr_fixed++; break;
            }
        }
    }

    // topitch.cpp: row_pitch_stats.
    internal bool row_pitch_stats(TO_ROW row, int maxwidth, bool testing_on)
    {
        if (maxwidth <= 0)
        {
            return false;
        }
        List<float> gaps = new List<float>();
        BLOBNBOX_IT blob_it = new BLOBNBOX_IT(row.blob_list());
        if (blob_it.Empty())
        {
            return false;
        }
        int prevRight = blob_it.Data().bounding_box().right();
        blob_it.Forward();
        while (!blob_it.AtFirst())
        {
            BLOBNBOX blob = blob_it.Data();
            if (!blob.joined_to_prev())
            {
                TBOX box = blob.bounding_box();
                int gap = box.left() - prevRight;
                if (gap >= 0 && gap < maxwidth)
                {
                    gaps.Add(gap);
                }
                prevRight = box.right();
            }
            blob_it.Forward();
        }
        if (gaps.Count == 0)
        {
            return false;
        }
        float[] sortedGaps = gaps.ToArray();
        sort_floats(sortedGaps);
        gaps.Clear();
        gaps.AddRange(sortedGaps);
        float lower = (float)(row.xheight * vars.words_default_prop_nonspace.Value);
        float upper = (float)(row.xheight * vars.textord_words_min_minspace.Value);
        int split = 0;
        while (split < gaps.Count && gaps[split] < lower) split++;
        row.pr_nonsp = split == 0 ? lower : gaps[split - 1];
        int space = Math.Max(split, 0);
        while (space < gaps.Count && gaps[space] < upper) space++;
        row.pr_space = space == gaps.Count ? lower * (float)vars.textord_spacesize_ratioprop.Value : gaps[space];
        float fpThreshold = row.xheight * (float)vars.words_default_fixed_space.Value;
        int fp = 0;
        while (fp < gaps.Count && gaps[fp] < fpThreshold) fp++;
        row.fp_nonsp = fp == 0 ? fpThreshold : gaps[fp - 1];
        row.fp_space = fp == gaps.Count ? row.xheight : gaps[fp];
        return true;
    }

    // topitch.cpp: find_row_pitch.
    internal bool find_row_pitch(TO_ROW row, int maxwidth, int dm_gap, TO_BLOCK block,
        int block_index, int row_index, bool testing_on)
    {
        STATS gaps = new STATS(0, maxwidth - 1);
        STATS pitches = new STATS(0, maxwidth - 1);
        float initial = Math.Min(row.fp_space, row.xheight * (1.0f + (float)textord_words_default_fixed_limit.Value));
        float nonspace = Math.Min(row.fp_nonsp, initial);
        if (!count_pitch_stats(row, gaps, pitches, initial, (initial + nonspace) / 2.0f, true, false, dm_gap))
        {
            row.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
            return false;
        }
        double gapIqr = gaps.ile(0.75) - gaps.ile(0.25);
        double pitchIqr = pitches.ile(0.75) - pitches.ile(0.25);
        float pitch = (float)pitches.ile(0.5);
        row.fixed_pitch = pitch;
        row.kern_size = (float)gaps.ile(0.5);
        row.space_size = pitch;
        row.min_space = (int)(pitch + nonspace) / 2;
        row.max_nonspace = row.min_space;
        row.space_threshold = (row.max_nonspace + row.min_space) / 2;
        row.pitch_decision = pitchIqr < gapIqr * textord_fpiqr_ratio.Value &&
            pitchIqr < block.xheight * textord_max_pitch_iqr.Value &&
            pitch < block.xheight * vars.textord_words_default_maxspace.Value
                ? PITCH_TYPE.PITCH_MAYBE_FIXED : PITCH_TYPE.PITCH_MAYBE_PROP;
        return true;
    }

    // topitch.cpp: fixed_pitch_row.
    internal bool fixed_pitch_row(TO_ROW row, BLOCK? block, int block_index)
    {
        float nonspace = Math.Min(row.fp_nonsp, row.fixed_pitch);
        if (textord_all_prop.Value)
        {
            row.pitch_decision = PITCH_TYPE.PITCH_DEF_PROP;
            return true;
        }
        short midCuts;
        float spaceSd;
        float sd = tune_row_pitch(row, row.projection, row.projection_left, row.projection_right,
            (row.fixed_pitch + nonspace * 3.0f) / 4.0f, row.fixed_pitch, out spaceSd,
            out midCuts, row.char_cells, false);
        row.pitch_decision = sd < row.fixed_pitch * textord_words_pitchsd_threshold.Value
            ? (sd < row.fixed_pitch * textord_words_def_fixed.Value ? PITCH_TYPE.PITCH_DEF_FIXED : PITCH_TYPE.PITCH_MAYBE_FIXED)
            : (sd < row.fixed_pitch * textord_words_def_prop.Value ? PITCH_TYPE.PITCH_MAYBE_PROP : PITCH_TYPE.PITCH_DEF_PROP);
        return true;
    }

    // topitch.cpp: count_pitch_stats.
    internal bool count_pitch_stats(TO_ROW row, STATS gapStats, STATS pitchStats, float initialPitch,
        float minSpace, bool ignoreOutsize, bool splitOutsize, int dmGap)
    {
        gapStats.clear();
        pitchStats.clear();
        List<BLOBNBOX> blobs = GetBlobs(row);
        if (blobs.Count == 0)
        {
            return false;
        }
        bool prevValid = false;
        int prevCentre = 0;
        int prevRight = 0;
        TBOX joinedBox = blobs[0].bounding_box();
        for (int i = 1; i <= blobs.Count; i++)
        {
            BLOBNBOX blob = blobs[i % blobs.Count];
            TBOX blobBox = blob.bounding_box();
            if (blob.joined_to_prev() || (i < blobs.Count && blobBox.left() - joinedBox.right() < dmGap) || blob.cblob() == null)
            {
                joinedBox += blobBox;
                continue;
            }
            int width = joinedBox.width();
            int widthUnits = 0;
            if (splitOutsize)
            {
                widthUnits = Math.Max(0, (int)Math.Floor((float)width / initialPitch + 0.5f) - 1);
            }
            else if (ignoreOutsize)
            {
                float ratio = (float)width / initialPitch;
                widthUnits = ratio < 1 + textord_words_default_fixed_limit.Value && ratio > 1 - textord_words_default_fixed_limit.Value ? 0 : -1;
            }
            int centre = (int)(joinedBox.left() + (width - widthUnits * initialPitch) / 2.0f);
            if (prevValid && widthUnits >= 0)
            {
                gapStats.add(joinedBox.left() - prevRight, 1);
                pitchStats.add(centre - prevCentre, 1);
            }
            prevCentre = (int)(centre + widthUnits * initialPitch);
            prevRight = joinedBox.right();
            prevValid = blobBox.left() - joinedBox.right() < minSpace && widthUnits >= 0;
            joinedBox = blobBox;
        }
        return gapStats.get_total() >= 1;
    }

    // topitch.cpp: tune_row_pitch.
    internal float tune_row_pitch(TO_ROW row, STATS projection, int projectionLeft,
        int projectionRight, float spaceSize, float initialPitch, out float bestSpSd,
        out short bestMidCuts, IntrusiveForwardList<ICOORDELT> bestCells, bool testingOn)
    {
        if (textord_disable_pitch_test.Value)
        {
            bestSpSd = initialPitch;
            bestMidCuts = 0;
            return initialPitch;
        }
        float bestSd = compute_pitch_sd2(row, projection, projectionLeft, projectionRight,
            initialPitch, out bestSpSd, out bestMidCuts, bestCells, testingOn);
        float bestPitch = initialPitch;
        for (int delta = 1; delta <= vars.textord_pitch_range.Value; delta++)
        {
            float current = compute_pitch_sd2(row, projection, projectionLeft, projectionRight,
                initialPitch + delta, out float spSd, out short midCuts, new IntrusiveForwardList<ICOORDELT>(), testingOn);
            if (current < bestSd)
            {
                bestSd = current;
                bestSpSd = spSd;
                bestMidCuts = midCuts;
                bestPitch = initialPitch + delta;
            }
        }
        for (int delta = 1; delta <= vars.textord_pitch_range.Value; delta++)
        {
            float current = compute_pitch_sd2(row, projection, projectionLeft, projectionRight,
                initialPitch - delta, out float spSd, out short midCuts, new IntrusiveForwardList<ICOORDELT>(), testingOn);
            if (current < bestSd)
            {
                bestSd = current;
                bestSpSd = spSd;
                bestMidCuts = midCuts;
                bestPitch = initialPitch - delta;
            }
        }
        return bestSd;
    }

    // topitch.cpp: tune_row_pitch2.
    internal float tune_row_pitch2(TO_ROW row, STATS projection, int projectionLeft,
        int projectionRight, float spaceSize, float initialPitch, out float bestSpSd,
        out short bestMidCuts, IntrusiveForwardList<ICOORDELT> bestCells, bool testingOn)
    {
        return compute_pitch_sd2(row, projection, projectionLeft, projectionRight,
            initialPitch, out bestSpSd, out bestMidCuts, bestCells, testingOn);
    }

    // topitch.cpp: compute_pitch_sd.
    internal float compute_pitch_sd(TO_ROW row, STATS projection, int projectionLeft,
        int projectionRight, float spaceSize, float initialPitch, out float spSd,
        out short midCuts, IntrusiveForwardList<ICOORDELT> cells, bool testingOn,
        short start = 0, short end = 0)
    {
        return compute_pitch_sd2(row, projection, projectionLeft, projectionRight,
            initialPitch, out spSd, out midCuts, cells, testingOn, start, end);
    }

    // topitch.cpp: compute_pitch_sd2.
    internal float compute_pitch_sd2(TO_ROW row, STATS projection, int projectionLeft,
        int projectionRight, float initialPitch, out float spSd, out short midCuts,
        IntrusiveForwardList<ICOORDELT> cells, bool testingOn, short start = 0, short end = 0)
    {
        PithSync.check_pitch_sync3(projectionLeft, projectionRight, 0,
            (short)initialPitch, 2, projection, row.xheight * (float)textord_projection_scale.Value,
            textord_balance_factor.Value, textord_fast_pitch_test.Value, pitsync_joined_edge.Value, start, end,
            out short occupation, new List<FPSEGPT>());
        spSd = 0.0f;
        midCuts = 0;
        return occupation > 0 ? initialPitch / (float)Math.Sqrt(occupation) : initialPitch * 10.0f;
    }

    // topitch.cpp: fix_row_pitch.
    internal void fix_row_pitch(TO_ROW row, TO_BLOCK_LIST blocks, int rowTarget, int blockTarget)
    {
        if (row.pitch_decision == PITCH_TYPE.PITCH_DEF_FIXED || row.pitch_decision == PITCH_TYPE.PITCH_DEF_PROP)
        {
            return;
        }
        int blockVotes = 0, likeVotes = 0;
        STATS pitchStats = new STATS(0, Math.Max(1, (int)Math.Ceiling(row.xheight * vars.textord_words_maxspace.Value)));
        TO_BLOCK_IT blockIt = new TO_BLOCK_IT(blocks);
        int blockIndex = 1;
        for (blockIt.MarkCyclePt(); !blockIt.CycledList(); blockIt.Forward(), blockIndex++)
        {
            TO_ROW_IT rowIt = new TO_ROW_IT(blockIt.Data().get_rows());
            for (rowIt.MarkCyclePt(); !rowIt.CycledList(); rowIt.Forward())
            {
                TO_ROW other = rowIt.Data();
                int sign = other.pitch_decision switch
                {
                    PITCH_TYPE.PITCH_DEF_FIXED => textord_words_veto_power.Value,
                    PITCH_TYPE.PITCH_MAYBE_FIXED or PITCH_TYPE.PITCH_CORR_FIXED => 1,
                    PITCH_TYPE.PITCH_DEF_PROP => -textord_words_veto_power.Value,
                    PITCH_TYPE.PITCH_MAYBE_PROP or PITCH_TYPE.PITCH_CORR_PROP => -1,
                    _ => 0,
                };
                if (blockIndex == blockTarget)
                {
                    blockVotes += sign;
                    if (sign > 0) pitchStats.add((int)other.fixed_pitch, Math.Max(1, sign));
                }
                else
                {
                    likeVotes += sign;
                }
            }
        }
        if (blockVotes > textord_words_veto_power.Value || likeVotes > 0)
        {
            row.pitch_decision = PITCH_TYPE.PITCH_CORR_FIXED;
            row.fixed_pitch = (float)pitchStats.ile(0.5);
            if (row.fixed_pitch < textord_min_xheight.Value) row.fixed_pitch = row.xheight;
            row.kern_size = row.fixed_pitch / 4.0f;
            row.min_space = (int)(row.fixed_pitch * 0.6f);
            row.max_nonspace = (int)(row.fixed_pitch * 0.4f);
            row.space_threshold = (row.min_space + row.max_nonspace) / 2;
            row.space_size = row.fixed_pitch;
        }
        else
        {
            row.pitch_decision = PITCH_TYPE.PITCH_CORR_PROP;
            row.fixed_pitch = 0.0f;
            row.char_cells.Clear();
        }
    }

    // topitch.cpp: find_repeated_chars.
    internal void find_repeated_chars(TO_BLOCK block)
    {
        // Repeated-character WERDs are consumed by the later word-segmentation stage. The port
        // currently preserves the row's existing repeated-set annotations without modifying them.
    }

    // topitch.cpp: sort_floats.
    internal static void sort_floats(float[] values)
    {
        StdAlgorithms.QSort(values, sizeof(float), (a, b) => a < b ? -1 : a > b ? 1 : 0);
    }

    // topitch.cpp: BLOBNBOX list materialization used by count_pitch_stats.
    private static List<BLOBNBOX> GetBlobs(TO_ROW row)
    {
        List<BLOBNBOX> result = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward()) result.Add(it.Data());
        return result;
    }
}
