// Port of Tesseract 5.5.5 src/textord/pitsync1.h and pitsync1.cpp.
//
// FPSEGPT, the fixed-pitch segmentation path, and make_illegal_segment are implemented here.
// ScrollView and tprintf diagnostics are omitted. The input/output use managed lists while
// retaining upstream short, int, float and double arithmetic at algorithm boundaries.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Textord;

/// <summary>A point in the legacy fixed-pitch segmentation path.</summary>
// pitsync1.h: FPSEGPT.
internal sealed class FPSEGPT
{
    private short mid_cuts;
    private int xpos;
    private FPSEGPT? pred;
    private double mean_sum;
    private double sq_sum;
    private double cost;

    internal bool faked;
    internal bool terminal;
    internal short fake_count;

    // pitsync1.cpp: FPSEGPT::FPSEGPT(int32_t).
    internal FPSEGPT(int x)
    {
        xpos = x;
        pred = null;
        mean_sum = 0.0;
        sq_sum = 0.0;
        cost = 0.0;
        faked = false;
        terminal = false;
        fake_count = 0;
        mid_cuts = 0;
    }

    // pitsync1.cpp: FPSEGPT::FPSEGPT(FPCUTPT *).
    internal FPSEGPT(FPCUTPT cutpt)
    {
        pred = null;
        mean_sum = cutpt.sum();
        sq_sum = cutpt.squares();
        cost = cutpt.cost_function();
        faked = cutpt.faked;
        terminal = cutpt.terminal;
        fake_count = cutpt.fake_count;
        xpos = cutpt.position();
        mid_cuts = cutpt.cheap_cuts();
    }

    // pitsync1.cpp: FPSEGPT::FPSEGPT(int32_t, bool, int16_t, int16_t, int16_t, int16_t, FPSEGPT_LIST *).
    internal FPSEGPT(int x, bool faking, short offset, short region_index, short pitch,
                     short pitch_error, IReadOnlyList<FPSEGPT> previous)
    {
        xpos = x;
        pred = null;
        mean_sum = 0.0;
        sq_sum = 0.0;
        cost = float.MaxValue;
        faked = faking;
        terminal = false;
        fake_count = 0;
        mid_cuts = 0;
        short best_fake = short.MaxValue;
        foreach (FPSEGPT segpt in previous)
        {
            if (segpt.fake_count < best_fake)
            {
                best_fake = segpt.fake_count;
            }
            int dist = x - segpt.xpos;
            if (dist < pitch - pitch_error || dist > pitch + pitch_error || segpt.terminal)
            {
                continue;
            }
            double total = segpt.mean_sum + dist;
            double sq_dist = dist * dist + segpt.sq_sum + offset * offset;
            double mean = total / region_index;
            double factor = mean - pitch;
            factor *= factor;
            factor += sq_dist / region_index - mean * mean;
            if (factor < cost)
            {
                cost = factor;
                pred = segpt;
                mean_sum = total;
                sq_sum = sq_dist;
                fake_count = (short)(segpt.fake_count + (faking ? 1 : 0));
                mid_cuts = segpt.mid_cuts;
            }
        }
        if (fake_count > best_fake + 1)
        {
            pred = null;
        }
    }

    internal int position() => xpos;
    internal double cost_function() => cost;
    internal double squares() => sq_sum;
    internal double sum() => mean_sum;
    internal FPSEGPT? previous() => pred;
    internal short cheap_cuts() => mid_cuts;

    // pitsync1.cpp: make_illegal_segment.
    internal static List<FPSEGPT> make_illegal_segment(IReadOnlyList<FPSEGPT> previous,
        TBOX blob_box, int region_index, short pitch, short pitch_error, double joined_edge)
    {
        List<FPSEGPT> result = new List<FPSEGPT>();
        int left = blob_box.left();
        int right = blob_box.right();
        int first = left + pitch_error;
        int last = right - pitch_error;
        for (int x = first; x <= last; x++)
        {
            if (x - left > pitch * joined_edge && right - x > pitch * joined_edge)
            {
                continue;
            }
            int leftDistance = x - left;
            int rightDistance = right - x;
            int distance = leftDistance < rightDistance ? leftDistance : rightDistance;
            short offset = (short)(distance < short.MaxValue ? distance : short.MaxValue);
            FPSEGPT candidate = new FPSEGPT(x, true, offset, (short)region_index,
                pitch, pitch_error, previous);
            if (candidate.previous() != null)
            {
                result.Add(candidate);
            }
        }
        return result;
    }
}

/// <summary>Legacy fixed-pitch segmentation for textord rows.</summary>
// pitsync1.cpp: check_pitch_sync and make_illegal_segment.
internal static class PitSync1
{
    // pitsync1.cpp: check_pitch_sync.
    internal static double check_pitch_sync(IReadOnlyList<BLOBNBOX> blobs, short pitch,
        short pitch_error, STATS projection, double joined_edge, out short occupation_count,
        List<FPSEGPT> seg_list)
    {
        seg_list.Clear();
        occupation_count = 0;
        if (blobs.Count == 0)
        {
            return 0.0;
        }
        if (pitch < 3)
        {
            pitch = 3;
        }
        if ((pitch - 3) / 2 < pitch_error)
        {
            pitch_error = (short)((pitch - 3) / 2);
        }
        TBOX currentBox = blobs[0].bounding_box();
        int leftEdge = currentBox.left() + pitch_error;
        for (int i = 1; i < blobs.Count; i++)
        {
            currentBox = blobs[i].bounding_box();
        }
        int rightEdge = currentBox.right();
        currentBox = blobs[0].bounding_box();
        int maxX = leftEdge;
        int minX = maxX - pitch + pitch_error * 2 + 1;
        int rightMax = rightEdge + pitch - pitch_error - 1;
        List<FPSEGPT> firstLayer = new List<FPSEGPT>();
        for (int x = minX; x <= maxX; x++)
        {
            firstLayer.Add(new FPSEGPT(x));
        }
        List<List<FPSEGPT>> lattice = new List<List<FPSEGPT>> { firstLayer };
        int minIndex = 0;
        short regionIndex = 1;
        double bestCost = float.MaxValue;
        FPSEGPT? bestEnd = null;
        short bestRegionIndex = 0;
        do
        {
            int leftBestX = -1;
            int rightBestX = -1;
            List<FPSEGPT> previousLayer = lattice[^1];
            List<FPSEGPT> nextLayer = new List<FPSEGPT>();
            minX += pitch - pitch_error;
            maxX += pitch + pitch_error;
            while (currentBox.right() < minX && minIndex < blobs.Count)
            {
                minIndex++;
                currentBox = blobs[minIndex % blobs.Count].bounding_box();
            }
            int maxIndex = minIndex;
            TBOX maxBox = currentBox;
            TBOX nextBox = blobs[(maxIndex + 1) % blobs.Count].bounding_box();
            for (int x = minX; x <= maxX && x <= rightMax; x++)
            {
                while (x < rightEdge && maxIndex < blobs.Count && x > maxBox.right())
                {
                    maxIndex++;
                    maxBox = nextBox;
                    nextBox = blobs[(maxIndex + 1) % blobs.Count].bounding_box();
                }
                bool legal = x <= maxBox.left() + pitch_error || x >= maxBox.right() - pitch_error ||
                    x >= rightEdge || (maxIndex < blobs.Count - 1 && x >= nextBox.left()) ||
                    (x - maxBox.left() > pitch * joined_edge && maxBox.right() - x > pitch * joined_edge);
                short offset;
                bool faking = false;
                if (legal)
                {
                    if (x - maxBox.left() > 0 && x - maxBox.left() <= pitch_error)
                    {
                        offset = (short)(x - maxBox.left());
                    }
                    else if (maxBox.right() - x > 0 && maxBox.right() - x <= pitch_error &&
                             (maxIndex >= blobs.Count - 1 || x < nextBox.left()))
                    {
                        offset = (short)(maxBox.right() - x);
                    }
                    else
                    {
                        offset = 0;
                    }
                }
                else
                {
                    offset = (short)projection.pile_count(x);
                    faking = true;
                }
                FPSEGPT point = new FPSEGPT(x, faking, offset, regionIndex, pitch,
                    pitch_error, previousLayer);
                if (point.previous() != null)
                {
                    nextLayer.Add(point);
                    if (x >= rightEdge - pitch_error)
                    {
                        point.terminal = true;
                        if (point.cost_function() < bestCost)
                        {
                            bestCost = point.cost_function();
                            bestEnd = point;
                            bestRegionIndex = regionIndex;
                            leftBestX = x;
                            rightBestX = x;
                        }
                        else if (point.cost_function() == bestCost && rightBestX == x - 1)
                        {
                            rightBestX = x;
                        }
                    }
                }
            }
            if (nextLayer.Count == 0)
            {
                if (bestEnd != null)
                {
                    break;
                }
                nextLayer = make_illegal_segment(previousLayer, currentBox, regionIndex,
                    pitch, pitch_error, joined_edge);
            }
            else if (rightBestX > leftBestX + 1)
            {
                leftBestX = (leftBestX + rightBestX + 1) / 2;
                foreach (FPSEGPT point in nextLayer)
                {
                    if (point.position() == leftBestX)
                    {
                        bestEnd = point;
                        break;
                    }
                }
            }
            lattice.Add(nextLayer);
            regionIndex++;
        }
        while (minX < rightEdge);

        for (FPSEGPT? point = bestEnd; point != null; point = point.previous())
        {
            seg_list.Add(point);
        }
        seg_list.Reverse();
        short bestCount = bestRegionIndex;
        double meanSum = seg_list[^1].sum();
        meanSum = meanSum * meanSum / bestCount;
        return seg_list[^1].squares() - meanSum;
    }

    // pitsync1.cpp: make_illegal_segment.
    internal static List<FPSEGPT> make_illegal_segment(IReadOnlyList<FPSEGPT> previous,
        TBOX blob_box, short region_index, short pitch, short pitch_error, double joined_edge)
    {
        _ = joined_edge;
        double bestCost = float.MaxValue;
        int minX = 0;
        int maxX = 0;
        foreach (FPSEGPT point in previous)
        {
            if (point.cost_function() < bestCost)
            {
                bestCost = point.cost_function();
                minX = point.position();
                maxX = minX;
            }
            else if (point.cost_function() == bestCost)
            {
                maxX = point.position();
            }
        }
        minX += pitch - pitch_error;
        maxX += pitch + pitch_error;
        List<FPSEGPT> result = new List<FPSEGPT>();
        for (int x = minX; x <= maxX; x++)
        {
            int offset = x - blob_box.left();
            if (blob_box.right() - x < offset)
            {
                offset = blob_box.right() - x;
            }
            FPSEGPT point = new FPSEGPT(x, false, (short)offset, region_index, pitch,
                pitch_error, previous);
            if (point.previous() != null)
            {
                point.faked = true;
                point.fake_count++;
                result.Add(point);
            }
        }
        return result;
    }
}
