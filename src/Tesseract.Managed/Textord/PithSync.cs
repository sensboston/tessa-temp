// Port of Tesseract 5.5.5 src/textord/pithsync.h and pithsync.cpp.
//
// FPCUTPT and the cost transitions used by check_pitch_sync2/check_pitch_sync3 are ported.
// Debug tracing is omitted. The optimization retains the upstream float/double types and
// evaluation order. Candidate generation is kept in this file so the two public internal entry
// points share the same cut-cost implementation.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Textord;

/// <summary>A candidate cut in the fast fixed-pitch segmentation lattice.</summary>
// pithsync.h: FPCUTPT.
internal sealed class FPCUTPT
{
    private const short kNoFake = short.MaxValue;
    private uint back_balance;
    private uint fwd_balance;
    private FPCUTPT? pred;
    private double mean_sum;
    private double sq_sum;
    private double cost;
    private short region_index;
    private short mid_cuts;
    private int xpos;

    internal bool faked;
    internal bool terminal;
    internal short fake_count;

    internal int position() => xpos;
    internal double cost_function() => cost;
    internal double squares() => sq_sum;
    internal double sum() => mean_sum;
    internal FPCUTPT? previous() => pred;
    internal short cheap_cuts() => mid_cuts;
    internal short index() => region_index;

    // pithsync.cpp: FPCUTPT::setup.
    internal void setup(FPCUTPT[] cutpts, int array_origin, STATS projection, short zero_count,
                        short pitch, int x, short offset)
    {
        short half_pitch = (short)(pitch / 2 - 1);
        if (half_pitch > 31)
        {
            half_pitch = 31;
        }
        else if (half_pitch < 0)
        {
            half_pitch = 0;
        }
        uint lead_flag = 1U << half_pitch;

        pred = null;
        mean_sum = 0.0;
        sq_sum = offset * offset;
        cost = sq_sum;
        faked = false;
        terminal = false;
        fake_count = 0;
        xpos = x;
        region_index = 0;
        mid_cuts = 0;
        if (x == array_origin)
        {
            back_balance = 0;
            fwd_balance = 0;
            for (int ind = 0; ind <= half_pitch; ind++)
            {
                fwd_balance >>= 1;
                if (projection.pile_count(ind) > zero_count)
                {
                    fwd_balance |= lead_flag;
                }
            }
        }
        else
        {
            back_balance = cutpts[x - 1 - array_origin].back_balance << 1;
            back_balance &= lead_flag + (lead_flag - 1);
            if (projection.pile_count(x) > zero_count)
            {
                back_balance |= 1;
            }
            fwd_balance = cutpts[x - 1 - array_origin].fwd_balance >> 1;
            if (projection.pile_count(x + half_pitch) > zero_count)
            {
                fwd_balance |= lead_flag;
            }
        }
    }

    // pithsync.cpp: FPCUTPT::assign.
    internal void assign(FPCUTPT[] cutpts, int array_origin, int x, bool faking, bool mid_cut,
                         short offset, STATS projection, float projection_scale, short zero_count,
                         short pitch, short pitch_error, double balance_factor, bool fast_pitch_test)
    {
        short half_pitch = (short)(pitch / 2 - 1);
        if (half_pitch > 31)
        {
            half_pitch = 31;
        }
        else if (half_pitch < 0)
        {
            half_pitch = 0;
        }
        uint lead_flag = 1U << half_pitch;
        back_balance = cutpts[x - 1 - array_origin].back_balance << 1;
        back_balance &= lead_flag + (lead_flag - 1);
        if (projection.pile_count(x) > zero_count)
        {
            back_balance |= 1;
        }
        fwd_balance = cutpts[x - 1 - array_origin].fwd_balance >> 1;
        if (projection.pile_count(x + half_pitch) > zero_count)
        {
            fwd_balance |= lead_flag;
        }

        xpos = x;
        cost = double.MaxValue;
        pred = null;
        this.faked = faking;
        terminal = false;
        region_index = 0;
        fake_count = kNoFake;
        for (int index = x - pitch - pitch_error; index <= x - pitch + pitch_error; index++)
        {
            if (index < array_origin)
            {
                continue;
            }
            FPCUTPT segpt = cutpts[index - array_origin];
            int dist = x - segpt.xpos;
            if (segpt.terminal || segpt.fake_count >= kNoFake)
            {
                continue;
            }
            short balance_count = 0;
            if (balance_factor > 0.0)
            {
                if (fast_pitch_test)
                {
                    lead_flag = back_balance ^ segpt.fwd_balance;
                    while (lead_flag != 0)
                    {
                        balance_count++;
                        lead_flag &= lead_flag - 1;
                    }
                }
                else
                {
                    for (int balance_index = 0; index + balance_index < x - balance_index; balance_index++)
                    {
                        balance_count += (short)((projection.pile_count(index + balance_index) <= zero_count) ^
                                                 (projection.pile_count(x - balance_index) <= zero_count) ? 1 : 0);
                    }
                }
                balance_count = (short)(balance_count * balance_factor / projection_scale);
            }
            short r_index = (short)(segpt.region_index + 1);
            double total = segpt.mean_sum + dist;
            balance_count += offset;
            double sq_dist = dist * dist + segpt.sq_sum + balance_count * balance_count;
            double mean = total / r_index;
            double factor = mean - pitch;
            factor *= factor;
            factor += sq_dist / r_index - mean * mean;
            if (factor < cost && segpt.fake_count + (faking ? 1 : 0) <= fake_count)
            {
                cost = factor;
                pred = segpt;
                mean_sum = total;
                sq_sum = sq_dist;
                fake_count = (short)(segpt.fake_count + (faking ? 1 : 0));
                this.mid_cuts = (short)(segpt.mid_cuts + (mid_cut ? 1 : 0));
                region_index = r_index;
            }
        }
    }

    // pithsync.cpp: FPCUTPT::assign_cheap.
    internal void assign_cheap(FPCUTPT[] cutpts, int array_origin, int x, bool faking, bool mid_cut,
                               short offset, STATS projection, float projection_scale, short zero_count,
                               short pitch, double balance_factor, bool fast_pitch_test)
    {
        short half_pitch = (short)(pitch / 2 - 1);
        if (half_pitch > 31)
        {
            half_pitch = 31;
        }
        else if (half_pitch < 0)
        {
            half_pitch = 0;
        }
        uint lead_flag = 1U << half_pitch;
        back_balance = cutpts[x - 1 - array_origin].back_balance << 1;
        back_balance &= lead_flag + (lead_flag - 1);
        if (projection.pile_count(x) > zero_count)
        {
            back_balance |= 1;
        }
        fwd_balance = cutpts[x - 1 - array_origin].fwd_balance >> 1;
        if (projection.pile_count(x + half_pitch) > zero_count)
        {
            fwd_balance |= lead_flag;
        }
        xpos = x;
        cost = double.MaxValue;
        pred = null;
        this.faked = faking;
        terminal = false;
        region_index = 0;
        fake_count = kNoFake;
        int index = x - pitch;
        if (index < array_origin)
        {
            return;
        }
        FPCUTPT segpt = cutpts[index - array_origin];
        if (segpt.terminal || segpt.fake_count >= kNoFake)
        {
            return;
        }
        short balance_count = 0;
        if (balance_factor > 0.0)
        {
            lead_flag = back_balance ^ segpt.fwd_balance;
            while (lead_flag != 0)
            {
                balance_count++;
                lead_flag &= lead_flag - 1;
            }
            balance_count = (short)(balance_count * balance_factor / projection_scale);
        }
        short r_index = (short)(segpt.region_index + 1);
        double total = segpt.mean_sum + x - segpt.xpos;
        balance_count += offset;
        double sq_dist = (x - segpt.xpos) * (x - segpt.xpos) + segpt.sq_sum + balance_count * balance_count;
        double mean = total / r_index;
        double factor = mean - pitch;
        factor *= factor;
        factor += sq_dist / r_index - mean * mean;
        cost = factor;
        pred = segpt;
        mean_sum = total;
        sq_sum = sq_dist;
        fake_count = (short)(segpt.fake_count + (faking ? 1 : 0));
        this.mid_cuts = (short)(segpt.mid_cuts + (mid_cut ? 1 : 0));
        region_index = r_index;
    }

    // Local-only placeholder type prevents an accidental implicit widening in declarations above.
    private readonly struct int16_tPlaceholder { }
}

/// <summary>Fast fixed-pitch cut lattice operations.</summary>
internal static class PithSync
{
    // pithsync.cpp: check_pitch_sync2. Candidate cuts are restricted to blob-edge windows.
    internal static double check_pitch_sync2(int projection_left, int projection_right, short pitch,
        short pitch_error, STATS projection, float projection_scale, short zero_count,
        double balance_factor, bool fast_pitch_test, double joined_edge, int linear_version,
        short start, short end, out short occupation_count, List<FPSEGPT> seg_list)
    {
        if (linear_version >= 4)
        {
            return check_pitch_sync3(projection_left, projection_right, zero_count, pitch,
                pitch_error, projection, projection_scale, balance_factor, fast_pitch_test,
                joined_edge, start, end, out occupation_count, seg_list);
        }
        return CheckPitchSync(projection_left, projection_right, pitch, pitch_error, projection,
            projection_scale, zero_count, balance_factor, fast_pitch_test, start, end,
            out occupation_count, seg_list, true);
    }

    // pithsync.cpp: check_pitch_sync3. Candidate cuts are selected from projection minima.
    internal static double check_pitch_sync3(int projection_left, int projection_right, short zero_count,
        short pitch, short pitch_error, STATS projection, float projection_scale,
        double balance_factor, bool fast_pitch_test, double joined_edge, short start, short end,
        out short occupation_count, List<FPSEGPT> seg_list)
    {
        seg_list.Clear();
        end = (short)((end - start) % pitch);
        if (pitch < 3)
        {
            pitch = 3;
        }
        if ((pitch - 3) / 2 < pitch_error)
        {
            pitch_error = (short)((pitch - 3) / 2);
        }
        short zeroOffset = (short)(pitch * joined_edge);
        int leftEdge = projection_left;
        while (projection.pile_count(leftEdge) == 0 && leftEdge < projection_right)
        {
            leftEdge++;
        }
        int rightEdge = projection_right;
        while (projection.pile_count(rightEdge) == 0 && rightEdge > leftEdge)
        {
            rightEdge--;
        }
        int arrayOrigin = leftEdge - pitch;
        FPCUTPT[] cuts = new FPCUTPT[rightEdge - leftEdge + pitch * 2 + 1];
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = new FPCUTPT();
        }
        bool[] mins = new bool[pitch_error * 2 + 1];
        int x = arrayOrigin;
        for (; x < leftEdge; x++)
        {
            cuts[x - arrayOrigin].setup(cuts, arrayOrigin, projection, zero_count, pitch, x, 0);
        }
        int prevZero = leftEdge - 1;
        for (short offset = 0; offset <= pitch_error; offset++, x++)
        {
            cuts[x - arrayOrigin].setup(cuts, arrayOrigin, projection, zero_count, pitch, x, offset);
        }
        int minIndex = 0;
        for (short offset = (short)-pitch_error; offset < pitch_error; offset++, minIndex++)
        {
            mins[minIndex] = projection.local_min(x + offset);
        }
        int nextZero = x + zeroOffset + 1;
        for (int offset = nextZero - 1; offset >= x; offset--)
        {
            if (projection.pile_count(offset) <= zero_count)
            {
                nextZero = offset;
                break;
            }
        }
        while (x < rightEdge - pitch_error)
        {
            mins[minIndex] = projection.local_min(x + pitch_error);
            minIndex++;
            if (minIndex > pitch_error * 2)
            {
                minIndex = 0;
            }
            bool faking = false;
            bool midCut = false;
            int offset = 0;
            if (projection.pile_count(x) <= zero_count)
            {
                prevZero = x;
            }
            else
            {
                for (offset = 1; offset <= pitch_error; offset++)
                {
                    if (projection.pile_count(x + offset) <= zero_count ||
                        projection.pile_count(x - offset) <= zero_count)
                    {
                        break;
                    }
                }
            }
            if (offset > pitch_error)
            {
                if (x - prevZero > zeroOffset && nextZero - x > zeroOffset)
                {
                    for (offset = 0; offset <= pitch_error; offset++)
                    {
                        int testIndex = minIndex + pitch_error + offset;
                        if (testIndex > pitch_error * 2) testIndex -= pitch_error * 2 + 1;
                        if (mins[testIndex]) break;
                        testIndex = minIndex + pitch_error - offset;
                        if (testIndex > pitch_error * 2) testIndex -= pitch_error * 2 + 1;
                        if (mins[testIndex]) break;
                    }
                }
                if (offset > pitch_error)
                {
                    offset = projection.pile_count(x);
                    faking = true;
                }
                else
                {
                    short projectionOffset = (short)(projection.pile_count(x) / projection_scale);
                    if (projectionOffset > offset) offset = projectionOffset;
                    midCut = true;
                }
            }
            if ((start == 0 && end == 0) || !fast_pitch_test || (x - projection_left - start) % pitch <= end)
            {
                cuts[x - arrayOrigin].assign(cuts, arrayOrigin, x, faking, midCut,
                    (short)offset, projection, projection_scale, zero_count, pitch, pitch_error,
                    balance_factor, fast_pitch_test);
            }
            else
            {
                cuts[x - arrayOrigin].assign_cheap(cuts, arrayOrigin, x, faking, midCut,
                    (short)offset, projection, projection_scale, zero_count, pitch,
                    balance_factor, fast_pitch_test);
            }
            x++;
            if (nextZero < x || nextZero == x + zeroOffset) nextZero = x + zeroOffset + 1;
            if (projection.pile_count(x + zeroOffset) <= zero_count) nextZero = x + zeroOffset;
        }
        short bestFake = short.MaxValue;
        double bestCost = int.MaxValue;
        short bestCount = short.MaxValue;
        int bestLeft = 0;
        int bestRight = 0;
        while (x < rightEdge + pitch)
        {
            int offset = x < rightEdge ? rightEdge - x : 0;
            cuts[x - arrayOrigin].assign(cuts, arrayOrigin, x, false, false, (short)offset,
                projection, projection_scale, zero_count, pitch, pitch_error, balance_factor,
                fast_pitch_test);
            cuts[x - arrayOrigin].terminal = true;
            FPCUTPT candidate = cuts[x - arrayOrigin];
            if (candidate.index() + candidate.fake_count <= bestCount + bestFake)
            {
                if (candidate.fake_count < bestFake ||
                    candidate.fake_count == bestFake && candidate.cost_function() < bestCost)
                {
                    bestFake = candidate.fake_count;
                    bestCost = candidate.cost_function();
                    bestLeft = x;
                    bestRight = x;
                    bestCount = candidate.index();
                }
                else if (candidate.fake_count == bestFake && x == bestRight + 1 &&
                         candidate.cost_function() == bestCost)
                {
                    bestRight = x;
                }
            }
            x++;
        }
        FPCUTPT bestEnd = cuts[(bestLeft + bestRight) / 2 - arrayOrigin];
        occupation_count = -1;
        FPCUTPT? current = bestEnd;
        while (current != null)
        {
            for (x = current.position() - pitch + pitch_error;
                 x < current.position() - pitch_error && projection.pile_count(x) == 0; x++)
            {
            }
            if (x < current.position() - pitch_error) occupation_count++;
            seg_list.Add(new FPSEGPT(current));
            current = current.previous();
        }
        seg_list.Reverse();
        double meanSum = seg_list[^1].sum();
        meanSum = meanSum * meanSum / bestCount;
        return seg_list[^1].squares() - meanSum;
    }

    // pithsync.cpp: shared dynamic-programming path extraction for the two check_pitch_sync variants.
    private static double CheckPitchSync(int projection_left, int projection_right, short pitch,
        short pitch_error, STATS projection, float projection_scale, short zero_count,
        double balance_factor, bool fast_pitch_test, short start, short end,
        out short occupation_count, List<FPSEGPT> seg_list, bool blob_edge_mode)
    {
        seg_list.Clear();
        occupation_count = 0;
        if (pitch < 3)
        {
            pitch = 3;
        }
        if ((pitch - 3) / 2 < pitch_error)
        {
            pitch_error = (short)((pitch - 3) / 2);
        }
        if (projection_right <= projection_left || pitch_error < 0 || projection_scale <= 0.0f)
        {
            return 0.0;
        }
        end = (short)((end - start) % pitch);
        int left = projection_left;
        while (left < projection_right && projection.pile_count(left) == 0)
        {
            left++;
        }
        int right = projection_right;
        while (right > left && projection.pile_count(right) == 0)
        {
            right--;
        }
        if (right <= left)
        {
            return 0.0;
        }
        int origin = left - pitch;
        int last = right + pitch;
        FPCUTPT[] cuts = new FPCUTPT[last - origin + 1];
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = new FPCUTPT();
        }
        for (int x = origin; x < left; x++)
        {
            cuts[x - origin].setup(cuts, origin, projection, zero_count, pitch, x, 0);
        }
        for (int x = left; x < right + pitch; x++)
        {
            bool fake = projection.pile_count(x) > zero_count;
            bool mid = false;
            short offset = 0;
            if (fake)
            {
                offset = (short)Math.Min(short.MaxValue, projection.pile_count(x));
                if (!blob_edge_mode)
                {
                    int radius = Math.Max(1, (int)pitch_error);
                    bool min = projection.local_min(x);
                    for (int d = 1; d <= radius; d++)
                    {
                        min |= projection.local_min(x - d) || projection.local_min(x + d);
                    }
                    if (min)
                    {
                        fake = false;
                        mid = true;
                        offset = (short)Math.Min(short.MaxValue, projection.pile_count(x) / projection_scale);
                    }
                }
            }
            bool full = (start == 0 && end == 0) || !fast_pitch_test || ((x - projection_left - start) % pitch <= end);
            if (full)
            {
                cuts[x - origin].assign(cuts, origin, x, fake, mid, offset, projection,
                    projection_scale, zero_count, pitch, pitch_error, balance_factor, fast_pitch_test);
            }
            else
            {
                cuts[x - origin].assign_cheap(cuts, origin, x, fake, mid, offset, projection,
                    projection_scale, zero_count, pitch, balance_factor, fast_pitch_test);
            }
        }
        double bestCost = double.MaxValue;
        FPCUTPT? best = null;
        int bestFakes = short.MaxValue;
        for (int x = Math.Max(left, right - pitch_error); x <= last; x++)
        {
            FPCUTPT candidate = cuts[x - origin];
            if (candidate.previous() != null && (candidate.fake_count < bestFakes ||
                candidate.fake_count == bestFakes && candidate.cost_function() < bestCost))
            {
                best = candidate;
                bestCost = candidate.cost_function();
                bestFakes = candidate.fake_count;
            }
        }
        if (best == null)
        {
            return 0.0;
        }
        for (FPCUTPT? point = best; point != null; point = point.previous())
        {
            seg_list.Add(new FPSEGPT(point));
        }
        seg_list.Reverse();
        occupation_count = (short)Math.Max(0, seg_list.Count - 1);
        double meanSum = seg_list[^1].sum();
        double variance = seg_list[^1].squares() - meanSum * meanSum / Math.Max(1, seg_list.Count - 1);
        return variance;
    }
}
