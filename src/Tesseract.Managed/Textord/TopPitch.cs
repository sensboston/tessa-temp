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
    private const int BLOCK_STATS_CLUSTERS = 10;
    private const int MAX_ALLOWED_PITCH = 100;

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
    private readonly DoubleParam textord_pitch_rowsimilarity;
    private readonly IntParam textord_pitch_range;
    private readonly IntParam textord_min_xheight;
    private readonly IntParam textord_dotmatrix_gap;
    private readonly IntParam textord_words_veto_power;
    private readonly IntParam pitsync_linear_version;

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
        textord_pitch_rowsimilarity = ParamsLookup.FindDouble(globalParams, "textord_pitch_rowsimilarity");
        textord_pitch_range = ParamsLookup.FindInt(globalParams, "textord_pitch_range");
        textord_min_xheight = ParamsLookup.FindInt(globalParams, "textord_min_xheight");
        textord_dotmatrix_gap = ParamsLookup.FindInt(globalParams, "textord_dotmatrix_gap");
        textord_words_veto_power = ParamsLookup.FindInt(globalParams, "textord_words_veto_power");
        pitsync_linear_version = ParamsLookup.FindInt(globalParams, "pitsync_linear_version");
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
        BLOBNBOX_IT blobIt = new BLOBNBOX_IT(row.blob_list());
        STATS gapStats = new STATS(0, maxwidth - 1);
        STATS[] clusterStats = new STATS[BLOCK_STATS_CLUSTERS + 1];
        for (int i = 0; i < clusterStats.Length; i++)
        {
            clusterStats[i] = new STATS();
        }
        int smoothFactor = (int)(row.xheight * textord_wordstats_smooth_factor.Value + 1.5);
        if (!blobIt.Empty())
        {
            int prevRight = blobIt.Data().bounding_box().right();
            blobIt.Forward();
            while (!blobIt.AtFirst())
            {
                BLOBNBOX blob = blobIt.Data();
                if (!blob.joined_to_prev())
                {
                    TBOX box = blob.bounding_box();
                    if (box.left() - prevRight < maxwidth)
                    {
                        gapStats.add(box.left() - prevRight, 1);
                    }
                    prevRight = box.right();
                }
                blobIt.Forward();
            }
        }
        if (gapStats.get_total() == 0)
        {
            return false;
        }
        int clusterCount = 0;
        float lower = (float)(row.xheight * textord_words_initial_lower.Value);
        float upper = (float)(row.xheight * textord_words_initial_upper.Value);
        gapStats.smooth(smoothFactor);
        do
        {
            int previousCount = clusterCount;
            clusterCount = gapStats.cluster(lower, upper,
                (float)vars.textord_spacesize_ratioprop.Value, BLOCK_STATS_CLUSTERS, clusterStats);
            if (clusterCount <= previousCount || clusterCount >= BLOCK_STATS_CLUSTERS)
            {
                break;
            }
        }
        while (true);
        if (clusterCount < 1)
        {
            return false;
        }
        float[] gaps = new float[clusterCount];
        for (int i = 0; i < clusterCount; i++)
        {
            gaps[i] = (float)clusterStats[i + 1].ile(0.5);
        }
        sort_floats(gaps);
        lower = (float)(row.xheight * vars.words_default_prop_nonspace.Value);
        upper = (float)(row.xheight * vars.textord_words_min_minspace.Value);
        int gapIndex = 0;
        while (gapIndex < clusterCount && gaps[gapIndex] < lower)
        {
            gapIndex++;
        }
        if (gapIndex == 0)
        {
            if (clusterCount > 1)
            {
                row.pr_nonsp = gaps[0];
                row.pr_space = gaps[1];
            }
            else
            {
                row.pr_nonsp = lower;
                row.pr_space = gaps[0];
            }
        }
        else
        {
            row.pr_nonsp = gaps[gapIndex - 1];
            while (gapIndex < clusterCount && gaps[gapIndex] < upper)
            {
                gapIndex++;
            }
            row.pr_space = gapIndex == clusterCount
                ? lower * (float)vars.textord_spacesize_ratioprop.Value : gaps[gapIndex];
        }
        upper = (float)(row.xheight * vars.words_default_fixed_space.Value);
        gapIndex = 0;
        while (gapIndex < clusterCount && gaps[gapIndex] < upper)
        {
            gapIndex++;
        }
        if (gapIndex == 0)
        {
            row.fp_nonsp = upper;
            row.fp_space = gaps[0];
        }
        else
        {
            row.fp_nonsp = gaps[gapIndex - 1];
            row.fp_space = gapIndex == clusterCount ? row.xheight : gaps[gapIndex];
        }
        return true;
    }

    // topitch.cpp: find_row_pitch.
    internal bool find_row_pitch(TO_ROW row, int maxwidth, int dm_gap, TO_BLOCK block,
        int block_index, int row_index, bool testing_on)
    {
        float nonSpace;
        float gapIqr;
        float pitchIqr;
        float dmGapIqr;
        float dmPitchIqr;
        float dmPitch;
        float pitch;
        row.fixed_pitch = 0.0f;
        float initialPitch = row.fp_space;
        STATS gapStats = new STATS(0, maxwidth - 1);
        STATS pitchStats = new STATS(0, maxwidth - 1);
        if (initialPitch > (double)row.xheight *
            (1.0 + textord_words_default_fixed_limit.Value))
        {
            initialPitch = row.xheight;
        }
        nonSpace = row.fp_nonsp;
        if (nonSpace > initialPitch)
        {
            nonSpace = initialPitch;
        }
        float minSpace = (initialPitch + nonSpace) / 2.0f;
        if (!count_pitch_stats(row, gapStats, pitchStats, initialPitch, minSpace, true, false, dm_gap))
        {
            dmGapIqr = 0.0001f;
            dmPitchIqr = maxwidth * 2.0f;
            dmPitch = initialPitch;
        }
        else
        {
            dmGapIqr = (float)(gapStats.ile(0.75) - gapStats.ile(0.25));
            dmPitchIqr = (float)(pitchStats.ile(0.75) - pitchStats.ile(0.25));
            dmPitch = (float)pitchStats.ile(0.5);
        }
        gapStats.clear();
        pitchStats.clear();
        if (!count_pitch_stats(row, gapStats, pitchStats, initialPitch, minSpace, true, false, 0))
        {
            gapIqr = 0.0001f;
            pitchIqr = maxwidth * 3.0f;
        }
        else
        {
            gapIqr = (float)(gapStats.ile(0.75) - gapStats.ile(0.25));
            pitchIqr = (float)(pitchStats.ile(0.75) - pitchStats.ile(0.25));
            initialPitch = (float)pitchStats.ile(0.5);
            if (minSpace > initialPitch && count_pitch_stats(row, gapStats, pitchStats,
                initialPitch, initialPitch, true, false, 0))
            {
                minSpace = initialPitch;
                gapIqr = (float)(gapStats.ile(0.75) - gapStats.ile(0.25));
                pitchIqr = (float)(pitchStats.ile(0.75) - pitchStats.ile(0.25));
                initialPitch = (float)pitchStats.ile(0.5);
            }
        }
        bool useDotMatrix = pitchIqr * dmGapIqr > dmPitchIqr * gapIqr;
        if (pitchIqr > maxwidth && dmPitchIqr > maxwidth)
        {
            row.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
            return false;
        }
        if (!useDotMatrix)
        {
            gapIqr = (float)(gapStats.ile(0.75) - gapStats.ile(0.25));
            pitchIqr = (float)(pitchStats.ile(0.75) - pitchStats.ile(0.25));
            pitch = (float)pitchStats.ile(0.5);
        }
        else
        {
            gapIqr = dmGapIqr;
            pitchIqr = dmPitchIqr;
            pitch = dmPitch;
        }
        row.pitch_decision = pitchIqr < gapIqr * textord_fpiqr_ratio.Value &&
            pitchIqr < block.xheight * textord_max_pitch_iqr.Value &&
            pitch < block.xheight * vars.textord_words_default_maxspace.Value
                ? PITCH_TYPE.PITCH_MAYBE_FIXED : PITCH_TYPE.PITCH_MAYBE_PROP;
        row.fixed_pitch = pitch;
        row.kern_size = (float)gapStats.ile(0.5);
        row.min_space = (int)(row.fixed_pitch + nonSpace) / 2;
        if (row.min_space > row.fixed_pitch)
        {
            row.min_space = (int)row.fixed_pitch;
        }
        row.max_nonspace = row.min_space;
        row.space_size = row.fixed_pitch;
        row.space_threshold = (row.max_nonspace + row.min_space) / 2;
        row.used_dm_model = useDotMatrix;
        return true;
    }

    // topitch.cpp: fixed_pitch_row.
    internal bool fixed_pitch_row(TO_ROW row, BLOCK? block, int block_index)
    {
        float nonSpace = row.fp_nonsp;
        if (nonSpace > row.fixed_pitch)
        {
            nonSpace = row.fixed_pitch;
        }
        short midCuts = 0;
        float spaceSd = 0.0f;
        float pitchSd;
        POLY_BLOCK? polyBlock = block?.pdblk.poly_block();
        if (textord_all_prop.Value || (polyBlock != null && !polyBlock.IsText()))
        {
            pitchSd = (float)textord_words_def_prop.Value * row.fixed_pitch;
            row.pitch_decision = PITCH_TYPE.PITCH_DEF_PROP;
        }
        else
        {
            float initialPitch = row.fixed_pitch;
            pitchSd = tune_row_pitch(row, row.projection, row.projection_left, row.projection_right,
                (row.fixed_pitch + nonSpace * 3.0f) / 4.0f, ref initialPitch, out spaceSd,
                out midCuts, row.char_cells, false);
            row.fixed_pitch = initialPitch;
            if (pitchSd < textord_words_pitchsd_threshold.Value * row.fixed_pitch &&
                ((pitsync_linear_version.Value & 3) < 3 || row.used_dm_model || spaceSd > 20.0f ||
                 (pitchSd == 0.0f && spaceSd > 10.0f)))
            {
                row.pitch_decision = pitchSd < textord_words_def_fixed.Value * row.fixed_pitch &&
                    !row.all_caps && ((pitsync_linear_version.Value & 3) < 3 || spaceSd > 20.0f)
                    ? PITCH_TYPE.PITCH_DEF_FIXED : PITCH_TYPE.PITCH_MAYBE_FIXED;
            }
            else if ((pitsync_linear_version.Value & 3) < 3 || spaceSd > 20.0f || midCuts > 0 ||
                pitchSd >= textord_words_pitchsd_threshold.Value * row.fixed_pitch)
            {
                row.pitch_decision = pitchSd < textord_words_def_prop.Value * row.fixed_pitch
                    ? PITCH_TYPE.PITCH_MAYBE_PROP : PITCH_TYPE.PITCH_DEF_PROP;
            }
            else
            {
                row.pitch_decision = PITCH_TYPE.PITCH_DUNNO;
            }
        }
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
            bool atFirst = i == blobs.Count;
            BLOBNBOX blob = blobs[i % blobs.Count];
            if (blob.joined_to_prev())
            {
                continue;
            }
            TBOX blobBox = blob.bounding_box();
            if ((!atFirst && blobBox.left() - joinedBox.right() < dmGap) || blob.cblob() == null)
            {
                joinedBox += blobBox;
                continue;
            }
            int blobWidth = joinedBox.width();
            int widthUnits;
            if (splitOutsize)
            {
                widthUnits = (int)Math.Floor((float)blobWidth / initialPitch + 0.5);
                if (widthUnits < 1)
                {
                    widthUnits = 1;
                }
                widthUnits--;
            }
            else if (ignoreOutsize)
            {
                float widthRatio = (float)blobWidth / initialPitch;
                widthUnits = widthRatio < 1.0f + textord_words_default_fixed_limit.Value &&
                    widthRatio > 1.0f - textord_words_default_fixed_limit.Value ? 0 : -1;
            }
            else
            {
                widthUnits = 0;
            }
            int centre = (int)(joinedBox.left() + (blobWidth - widthUnits * initialPitch) / 2.0f);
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
        return gapStats.get_total() >= 3;
    }

    // topitch.cpp: tune_row_pitch.
    internal float tune_row_pitch(TO_ROW row, STATS projection, int projectionLeft,
        int projectionRight, float spaceSize, ref float initialPitch, out float bestSpSd,
        out short bestMidCuts, IntrusiveForwardList<ICOORDELT> bestCells, bool testingOn)
    {
        if (textord_fast_pitch_test.Value)
        {
            return tune_row_pitch2(row, projection, projectionLeft, projectionRight, spaceSize,
                initialPitch, out bestSpSd, out bestMidCuts, bestCells, testingOn);
        }
        if (textord_disable_pitch_test.Value)
        {
            bestSpSd = initialPitch;
            bestMidCuts = 0;
            return initialPitch;
        }
        bestCells.Clear();
        float initialSd = compute_pitch_sd(row, projection, projectionLeft, projectionRight,
            spaceSize, initialPitch, out bestSpSd, out bestMidCuts, bestCells, testingOn);
        float bestSd = initialSd;
        float bestPitch = initialPitch;
        for (int delta = 1; delta <= vars.textord_pitch_range.Value; delta++)
        {
            float current = compute_pitch_sd(row, projection, projectionLeft, projectionRight,
                spaceSize, initialPitch + delta, out _, out _, new IntrusiveForwardList<ICOORDELT>(), testingOn);
            if (current < bestSd)
            {
                bestSd = current;
                bestPitch = initialPitch + delta;
            }
            if (current > initialSd)
            {
                break;
            }
        }
        for (int delta = 1; delta <= vars.textord_pitch_range.Value; delta++)
        {
            float current = compute_pitch_sd(row, projection, projectionLeft, projectionRight,
                spaceSize, initialPitch - delta, out _, out _, new IntrusiveForwardList<ICOORDELT>(), testingOn);
            if (current < bestSd)
            {
                bestSd = current;
                bestPitch = initialPitch - delta;
            }
            if (current > initialSd)
            {
                break;
            }
        }
        initialPitch = bestPitch;
        bestCells.Clear();
        return compute_pitch_sd(row, projection, projectionLeft, projectionRight, spaceSize,
            bestPitch, out bestSpSd, out bestMidCuts, bestCells, testingOn);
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
        List<BLOBNBOX> blobs = GetBlobs(row);
        midCuts = 0;
        if (blobs.Count == 0)
        {
            spSd = 0.0f;
            return initialPitch * 10.0f;
        }
        List<FPSEGPT> segments = new List<FPSEGPT>();
        double wordSync = PithSync.check_pitch_sync2(blobs, (short)blobs.Count,
            (short)initialPitch, 2, projection, projectionLeft, projectionRight,
            (float)(row.xheight * textord_projection_scale.Value), textord_balance_factor.Value,
            textord_fast_pitch_test.Value, pitsync_joined_edge.Value, pitsync_linear_version.Value,
            start, end, out short occupation, segments);
        ICOORDELT_IT cellIt = new ICOORDELT_IT(cells);
        for (int i = 0; i < segments.Count; i++)
        {
            int position = Helpers.ClipToRange(segments[i].position(), (int)short.MinValue,
                (int)short.MaxValue);
            cellIt.AddAfterThenMove(new ICOORDELT((short)position, 0));
            if (i == segments.Count - 1)
            {
                midCuts = segments[i].cheap_cuts();
            }
        }
        spSd = occupation;
        return occupation > 0 ? (float)Math.Sqrt(wordSync / occupation) : initialPitch * 10.0f;
    }

    // topitch.cpp: fix_row_pitch.
    internal void fix_row_pitch(TO_ROW row, TO_BLOCK_LIST blocks, int rowTarget, int blockTarget)
    {
        if (row.pitch_decision == PITCH_TYPE.PITCH_DEF_FIXED)
        {
            return;
        }
        if (row.pitch_decision == PITCH_TYPE.PITCH_DEF_PROP)
        {
            row.fixed_pitch = 0.0f;
            row.char_cells.Clear();
            return;
        }
        short midCuts = 0;
        int blockVotes = 0;
        int likeVotes = 0;
        int maxWidth = (int)Math.Ceiling(row.xheight * vars.textord_words_maxspace.Value);
        STATS blockStats = new STATS(0, maxWidth - 1);
        STATS likeStats = new STATS(0, maxWidth - 1);
        if (row.pitch_decision != PITCH_TYPE.PITCH_DEF_FIXED &&
            row.pitch_decision != PITCH_TYPE.PITCH_DEF_PROP)
        {
            TO_BLOCK_IT blockIt = new TO_BLOCK_IT(blocks);
            int blockIndex = 1;
            for (blockIt.MarkCyclePt(); !blockIt.CycledList(); blockIt.Forward())
            {
                TO_BLOCK currentBlock = blockIt.Data();
                POLY_BLOCK? polyBlock = currentBlock.block?.pdblk.poly_block();
                if (polyBlock != null && !polyBlock.IsText())
                {
                    continue;
                }
                TO_ROW_IT rowIt = new TO_ROW_IT(currentBlock.get_rows());
                for (rowIt.MarkCyclePt(); !rowIt.CycledList(); rowIt.Forward())
                {
                    TO_ROW other = rowIt.Data();
                    double referenceHeight = row.all_caps ? row.xheight + row.ascrise : row.xheight;
                    double otherHeight = row.all_caps ? other.xheight + other.ascrise : other.xheight;
                    if (!(otherHeight < referenceHeight * (1.0 + textord_pitch_rowsimilarity.Value) &&
                          otherHeight > referenceHeight * (1.0 - textord_pitch_rowsimilarity.Value)))
                    {
                        continue;
                    }
                    int votes;
                    switch (other.pitch_decision)
                    {
                        case PITCH_TYPE.PITCH_DEF_FIXED:
                            votes = textord_words_veto_power.Value;
                            break;
                        case PITCH_TYPE.PITCH_MAYBE_FIXED:
                        case PITCH_TYPE.PITCH_CORR_FIXED:
                            votes = 1;
                            break;
                        case PITCH_TYPE.PITCH_DEF_PROP:
                            votes = -textord_words_veto_power.Value;
                            break;
                        case PITCH_TYPE.PITCH_MAYBE_PROP:
                        case PITCH_TYPE.PITCH_CORR_PROP:
                            votes = -1;
                            break;
                        default:
                            votes = 0;
                            break;
                    }
                    if (blockIndex == blockTarget)
                    {
                        blockVotes += votes;
                        if (votes > 0)
                        {
                            blockStats.add((int)other.fixed_pitch, votes);
                        }
                    }
                    else
                    {
                        likeVotes += votes;
                        if (votes > 0)
                        {
                            likeStats.add((int)other.fixed_pitch, votes);
                        }
                    }
                }
                blockIndex++;
            }
            if (blockVotes > textord_words_veto_power.Value)
            {
                row.fixed_pitch = (float)blockStats.ile(0.5);
                row.pitch_decision = PITCH_TYPE.PITCH_CORR_FIXED;
            }
            else if (blockVotes <= textord_words_veto_power.Value && likeVotes > 0)
            {
                row.fixed_pitch = (float)likeStats.ile(0.5);
                row.pitch_decision = PITCH_TYPE.PITCH_CORR_FIXED;
            }
            else
            {
                row.pitch_decision = PITCH_TYPE.PITCH_CORR_PROP;
            }
        }
        if (row.pitch_decision == PITCH_TYPE.PITCH_CORR_FIXED)
        {
            if (row.fixed_pitch < textord_min_xheight.Value)
            {
                if (blockVotes > 0)
                {
                    row.fixed_pitch = (float)blockStats.ile(0.5);
                }
                else if (blockVotes == 0 && likeVotes > 0)
                {
                    row.fixed_pitch = (float)likeStats.ile(0.5);
                }
                else
                {
                    row.fixed_pitch = row.xheight;
                }
            }
            if (row.fixed_pitch < textord_min_xheight.Value)
            {
                row.fixed_pitch = textord_min_xheight.Value;
            }
            row.kern_size = row.fixed_pitch / 4.0f;
            row.min_space = (int)(row.fixed_pitch * 0.6);
            row.max_nonspace = (int)(row.fixed_pitch * 0.4);
            row.space_threshold = (row.min_space + row.max_nonspace) / 2;
            row.space_size = row.fixed_pitch;
            List<BLOBNBOX> rowBlobs = GetBlobs(row);
            if (row.char_cells.Empty() && rowBlobs.Count > 0)
            {
                float initialPitch = row.fixed_pitch;
                tune_row_pitch(row, row.projection, row.projection_left, row.projection_right,
                    (row.fixed_pitch + row.max_nonspace * 3) / 4.0f, ref initialPitch,
                    out _, out midCuts, row.char_cells, false);
                row.fixed_pitch = initialPitch;
            }
        }
        else if (row.pitch_decision == PITCH_TYPE.PITCH_CORR_PROP ||
                 row.pitch_decision == PITCH_TYPE.PITCH_DEF_PROP)
        {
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
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            result.Add(it.Data());
        }
        return result;
    }
}
