// Port of the non-debug behavior in Tesseract 5.5.5 src/textord/underlin.cpp and the
// split_to_blob/fixed-chop path in src/textord/fpchop.cpp required by restore_underlined_blobs.
//
// Drawing and tprintf diagnostics are excluded. Outline/blob/row/block dependencies are real
// managed geometry types in CCStruct; fixed chopping retains the upstream fragment pairing,
// child-outline placement, pitch tolerance, and row insertion behavior.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TO_ROW_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>;

namespace Tesseract.Textord;

/// <summary>Finds and restores text blobs that were joined to underline/overline components.</summary>
internal static class Underlin
{
    // underlin.cpp: defaults for textord_underline_offset and textord_fp_chop_error.
    internal const double DefaultUnderlineOffset = 0.1;
    internal const int DefaultFixedPitchChopError = 2;

    // underlin.cpp: most_overlapping_row.
    internal static TO_ROW? most_overlapping_row(IReadOnlyList<TO_ROW> rows, BLOBNBOX blob)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(blob);
        if (rows.Count == 0)
        {
            return null;
        }

        TBOX blobBox = blob.bounding_box();
        int x = (blobBox.left() + blobBox.right()) / 2;
        int rowIndex = 0;
        int forwards = 0;
        bool cycled = false;
        TO_ROW row = rows[0];
        TO_ROW? bestRow = null;
        float bestOverlap = -int.MaxValue;
        float overlap;

        while (!cycled && row.baseline.y(x) + row.descdrop > blobBox.top())
        {
            bestRow = row;
            bestOverlap = (float)(blobBox.top() - row.baseline.y(x) + row.descdrop);
            AdvanceRow(rows, ref rowIndex, ref forwards, ref cycled);
            row = rows[rowIndex];
        }

        while (!cycled && row.baseline.y(x) + row.xheight + row.ascrise >= blobBox.bottom())
        {
            overlap = (float)(row.baseline.y(x) + row.xheight + row.ascrise);
            if (blobBox.top() < overlap)
            {
                overlap = blobBox.top();
            }
            if (blobBox.bottom() > row.baseline.y(x) + row.descdrop)
            {
                overlap -= blobBox.bottom();
            }
            else
            {
                overlap = (float)(overlap - (row.baseline.y(x) + row.descdrop));
            }
            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                bestRow = row;
            }
            AdvanceRow(rows, ref rowIndex, ref forwards, ref cycled);
            row = rows[rowIndex];
        }

        if (bestOverlap < 0 &&
            row.baseline.y(x) + row.xheight + row.ascrise - blobBox.bottom() > bestOverlap)
        {
            bestRow = row;
        }
        return bestRow;
    }

    private static void AdvanceRow(IReadOnlyList<TO_ROW> rows, ref int rowIndex, ref int forwards,
                                   ref bool cycled)
    {
        rowIndex++;
        if (rowIndex == rows.Count)
        {
            rowIndex = 0;
        }
        forwards++;
        cycled = forwards >= rows.Count;
    }

    // underlin.cpp: find_underlined_blobs.
    internal static void find_underlined_blobs(BLOBNBOX underline, QSPLINE baseline, float xheight,
                                                float baselineOffset, List<ICOORDELT> chopCells)
    {
        ArgumentNullException.ThrowIfNull(underline);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(chopCells);
        TBOX blobBox = underline.bounding_box();
        STATS upperProjection = new STATS(blobBox.left(), blobBox.right());
        STATS middleProjection = new STATS(blobBox.left(), blobBox.right());
        STATS lowerProjection = new STATS(blobBox.left(), blobBox.right());
        C_BLOB? cblob = underline.cblob();
        if (cblob == null)
        {
            throw new InvalidOperationException("find_underlined_blobs requires an outline-backed BLOBNBOX.");
        }

        C_OUTLINE_IT outlineIterator = new C_OUTLINE_IT(cblob.out_list());
        for (outlineIterator.MarkCyclePt(); !outlineIterator.CycledList(); outlineIterator.Forward())
        {
            vertical_cunderline_projection(outlineIterator.Data(), baseline, xheight, baselineOffset,
                                           lowerProjection, middleProjection, upperProjection);
        }

        // Keep x wider than TDimension so an outline whose right edge is short.MaxValue cannot
        // wrap and restart the scan, matching the upstream int loop.
        for (int x = blobBox.left(); x < blobBox.right(); x++)
        {
            if (middleProjection.pile_count(x) > 0)
            {
                int end = x + 1;
                while (end < blobBox.right() && middleProjection.pile_count(end) > 0)
                {
                    end++;
                }
                chopCells.Add(new ICOORDELT(unchecked((short)x), unchecked((short)end)));
                x = end;
            }
        }
    }

    // underlin.cpp: vertical_cunderline_projection.
    internal static void vertical_cunderline_projection(C_OUTLINE outline, QSPLINE baseline,
                                                         float xheight, float baselineOffset,
                                                         STATS lowerProjection, STATS middleProjection,
                                                         STATS upperProjection)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(lowerProjection);
        ArgumentNullException.ThrowIfNull(middleProjection);
        ArgumentNullException.ThrowIfNull(upperProjection);

        ICOORD position = outline.start_pos();
        for (int index = 0; index < outline.pathlength(); index++)
        {
            ICOORD step = outline.step(index);
            short lowerY;
            short upperY;
            if (step.x() > 0)
            {
                lowerY = unchecked((short)(int)Math.Floor(baseline.y(position.x()) + baselineOffset + 0.5));
                upperY = unchecked((short)(int)Math.Floor(baseline.y(position.x()) + baselineOffset + xheight + 0.5));
                if (position.y() >= lowerY)
                {
                    lowerProjection.add(position.x(), -lowerY);
                    if (position.y() >= upperY)
                    {
                        middleProjection.add(position.x(), lowerY - upperY);
                        upperProjection.add(position.x(), upperY - position.y());
                    }
                    else
                    {
                        middleProjection.add(position.x(), lowerY - position.y());
                    }
                }
                else
                {
                    lowerProjection.add(position.x(), -position.y());
                }
            }
            else if (step.x() < 0)
            {
                lowerY = unchecked((short)(int)Math.Floor(baseline.y(position.x() - 1) + baselineOffset + 0.5));
                upperY = unchecked((short)(int)Math.Floor(baseline.y(position.x() - 1) + baselineOffset + xheight + 0.5));
                if (position.y() >= lowerY)
                {
                    lowerProjection.add(position.x() - 1, lowerY);
                    if (position.y() >= upperY)
                    {
                        middleProjection.add(position.x() - 1, upperY - lowerY);
                        upperProjection.add(position.x() - 1, position.y() - upperY);
                    }
                    else
                    {
                        middleProjection.add(position.x() - 1, position.y() - lowerY);
                    }
                }
                else
                {
                    lowerProjection.add(position.x() - 1, position.y());
                }
            }
            position += step;
        }

        C_OUTLINE_IT childIterator = new C_OUTLINE_IT(outline.child());
        for (childIterator.MarkCyclePt(); !childIterator.CycledList(); childIterator.Forward())
        {
            vertical_cunderline_projection(childIterator.Data(), baseline, xheight, baselineOffset,
                                           lowerProjection, middleProjection, upperProjection);
        }
    }

    private static List<TO_ROW> SnapshotRows(TO_ROW_LIST rows)
    {
        List<TO_ROW> result = new List<TO_ROW>(rows.Length());
        TO_ROW_IT iterator = new TO_ROW_IT(rows);
        for (iterator.MarkCyclePt(); !iterator.CycledList(); iterator.Forward())
        {
            result.Add(iterator.Data());
        }
        return result;
    }

    // underlin.cpp: restore_underlined_blobs.
    internal static void restore_underlined_blobs(TO_BLOCK block,
                                                   double underlineOffset = DefaultUnderlineOffset,
                                                   int fixedPitchChopError = DefaultFixedPitchChopError)
    {
        ArgumentNullException.ThrowIfNull(block);
        List<TO_ROW> rows = SnapshotRows(block.get_rows());
        if (rows.Count == 0)
        {
            return;
        }

        BLOBNBOX_LIST residualUnderlines = new BLOBNBOX_LIST();
        BLOBNBOX_IT residualIterator = new BLOBNBOX_IT(residualUnderlines);
        BLOBNBOX_IT underlineIterator = new BLOBNBOX_IT(block.underlines);
        List<C_OUTLINE> leftOutlines = new List<C_OUTLINE>();
        List<C_OUTLINE> rightOutlines = new List<C_OUTLINE>();
        for (underlineIterator.MarkCyclePt(); !underlineIterator.CycledList(); underlineIterator.Forward())
        {
            BLOBNBOX underline = underlineIterator.Extract()!;
            TBOX blobBox = underline.bounding_box();
            TO_ROW? row = most_overlapping_row(rows, underline);
            if (row == null)
            {
                // Match the upstream early return: this extracted item is not reinserted.
                return;
            }

            List<ICOORDELT> chopCells = new List<ICOORDELT>();
            find_underlined_blobs(underline, row.baseline, row.xheight,
                                  (float)(row.xheight * underlineOffset), chopCells);
            BLOBNBOX? currentUnderline = underline;
            foreach (ICOORDELT cell in chopCells)
            {
                short chop = cell.x();
                if (cell.y() - chop > fixedPitchChopError + 1)
                {
                    SplitToBlob(currentUnderline, chop, fixedPitchChopError + 0.5f,
                                leftOutlines, rightOutlines);
                    if (leftOutlines.Count != 0)
                    {
                        residualIterator.AddAfterThenMove(new BLOBNBOX(new C_BLOB(leftOutlines)));
                    }
                    chop = cell.y();
                    SplitToBlob(null, chop, fixedPitchChopError + 0.5f,
                                leftOutlines, rightOutlines);
                    if (leftOutlines.Count != 0)
                    {
                        row.insert_blob(new BLOBNBOX(new C_BLOB(leftOutlines)));
                    }
                    currentUnderline = null;
                }
            }

            if (rightOutlines.Count != 0)
            {
                SplitToBlob(null, blobBox.right(), fixedPitchChopError + 0.5f,
                            leftOutlines, rightOutlines);
                if (leftOutlines.Count != 0)
                {
                    residualIterator.AddAfterThenMove(new BLOBNBOX(new C_BLOB(leftOutlines)));
                }
            }
            // The native implementation deletes currentUnderline whether or not it was split.
            currentUnderline = null;
        }

        if (!residualIterator.Empty())
        {
            BLOBNBOX_IT insertIterator = new BLOBNBOX_IT(block.underlines);
            residualIterator.MoveToFirst();
            for (residualIterator.MarkCyclePt(); !residualIterator.CycledList(); residualIterator.Forward())
            {
                insertIterator.AddAfterThenMove(residualIterator.Extract()!);
            }
        }
    }

    // fpchop.cpp: split_to_blob.
    private static void SplitToBlob(BLOBNBOX? blob, int chopCoordinate, float pitchError,
                                    List<C_OUTLINE> leftOutlines, List<C_OUTLINE> rightOutlines)
    {
        C_BLOB? realBlob = blob?.remove_cblob();
        if (rightOutlines.Count != 0 || realBlob != null)
        {
            FixedChopCBlob(realBlob, chopCoordinate, pitchError, leftOutlines, rightOutlines);
        }
    }

    // fpchop.cpp: fixed_chop_cblob.
    private static void FixedChopCBlob(C_BLOB? blob, int chopCoordinate, float pitchError,
                                       List<C_OUTLINE> leftOutlines, List<C_OUTLINE> rightOutlines)
    {
        if (rightOutlines.Count != 0)
        {
            C_OUTLINE[] oldRight = rightOutlines.ToArray();
            rightOutlines.Clear();
            List<C_OUTLINE> newRight = new List<C_OUTLINE>();
            foreach (C_OUTLINE oldOutline in oldRight)
            {
                FixedSplitCOutline(oldOutline, chopCoordinate, pitchError, leftOutlines, newRight);
            }
            rightOutlines.AddRange(newRight);
        }

        if (blob != null)
        {
            C_OUTLINE_LIST blobOutlines = blob.out_list();
            C_OUTLINE_IT outlineIterator = new C_OUTLINE_IT(blobOutlines);
            for (outlineIterator.MarkCyclePt(); !outlineIterator.CycledList(); outlineIterator.Forward())
            {
                C_OUTLINE outline = outlineIterator.Extract()!;
                FixedSplitCOutline(outline, chopCoordinate, pitchError, leftOutlines, rightOutlines);
            }
        }
    }

    // Detach a nested outline list before assigning its elements to newly built fragments.
    private static List<C_OUTLINE> ExtractOutlines(C_OUTLINE_LIST outlines)
    {
        List<C_OUTLINE> extracted = new List<C_OUTLINE>();
        C_OUTLINE_IT iterator = new C_OUTLINE_IT(outlines);
        for (iterator.MarkCyclePt(); !iterator.CycledList(); iterator.Forward())
        {
            extracted.Add(iterator.Extract()!);
        }
        return extracted;
    }

    // fpchop.cpp: fixed_split_coutline.
    private static void FixedSplitCOutline(C_OUTLINE source, int chopCoordinate, float pitchError,
                                           List<C_OUTLINE> leftOutlines,
                                           List<C_OUTLINE> rightOutlines)
    {
        TBOX sourceBox = source.bounding_box();
        if (sourceBox.left() + sourceBox.right() <= chopCoordinate * 2 &&
            sourceBox.right() < chopCoordinate + pitchError)
        {
            leftOutlines.Add(source);
            return;
        }
        if (sourceBox.left() + sourceBox.right() > chopCoordinate * 2 &&
            sourceBox.left() > chopCoordinate - pitchError)
        {
            rightOutlines.Insert(0, source);
            return;
        }

        List<OutlineFragment> leftFragments = new List<OutlineFragment>();
        List<OutlineFragment> rightFragments = new List<OutlineFragment>();
        if (!FixedChopCOutline(source, chopCoordinate, pitchError, leftFragments, rightFragments))
        {
            if (sourceBox.left() + sourceBox.right() <= chopCoordinate * 2)
            {
                leftOutlines.Add(source);
            }
            else
            {
                rightOutlines.Insert(0, source);
            }
            return;
        }

        List<C_OUTLINE> leftChildren = new List<C_OUTLINE>();
        List<C_OUTLINE> rightChildren = new List<C_OUTLINE>();
        List<C_OUTLINE> children = ExtractOutlines(source.child());
        foreach (C_OUTLINE child in children)
        {
            TBOX childBox = child.bounding_box();
            if (childBox.right() < chopCoordinate)
            {
                leftChildren.Add(child);
            }
            else if (childBox.left() > chopCoordinate)
            {
                rightChildren.Add(child);
            }
            else if (!FixedChopCOutline(child, chopCoordinate, 0.0f, leftFragments, rightFragments))
            {
                if (childBox.left() + childBox.right() <= chopCoordinate * 2)
                {
                    leftChildren.Add(child);
                }
                else
                {
                    rightChildren.Add(child);
                }
            }
        }

        CloseChoppedFragments(leftFragments, leftChildren, pitchError, leftOutlines);
        CloseChoppedFragments(rightFragments, rightChildren, pitchError, rightOutlines);
    }

    // fpchop.cpp: fixed_chop_coutline.
    private static bool FixedChopCOutline(C_OUTLINE source, int chopCoordinate, float pitchError,
                                          List<OutlineFragment> leftFragments,
                                          List<OutlineFragment> rightFragments)
    {
        int length = source.pathlength();
        if (length == 0)
        {
            return false;
        }

        ICOORD position = source.start_pos();
        short leftEdge = position.x();
        int tailIndex = 0;
        ICOORD tailPosition = position;
        for (int stepIndex = 0; stepIndex < length; stepIndex++)
        {
            if (position.x() < leftEdge)
            {
                leftEdge = position.x();
                tailIndex = stepIndex;
                tailPosition = position;
            }
            position += source.step(stepIndex);
        }
        if (leftEdge >= chopCoordinate || leftEdge >= chopCoordinate - pitchError)
        {
            return false;
        }

        int startIndex = tailIndex;
        bool firstFragment = true;
        int headIndex = tailIndex;
        ICOORD headPosition = tailPosition;
        int firstIndex = 0;
        ICOORD firstPosition = default;
        do
        {
            do
            {
                tailPosition += source.step(tailIndex);
                tailIndex++;
                if (tailIndex == length)
                {
                    tailIndex = 0;
                }
            }
            while (tailPosition.x() != chopCoordinate && tailIndex != startIndex);

            if (tailIndex == startIndex)
            {
                if (firstFragment)
                {
                    return false;
                }
                break;
            }

            if (!firstFragment)
            {
                SaveChopFragment(headIndex, headPosition, tailIndex, tailPosition, source, leftFragments);
            }
            else
            {
                firstIndex = tailIndex;
                firstPosition = tailPosition;
                firstFragment = false;
            }

            while (source.step(tailIndex).x() == 0)
            {
                tailPosition += source.step(tailIndex);
                tailIndex++;
                if (tailIndex == length)
                {
                    tailIndex = 0;
                }
            }
            headIndex = tailIndex;
            headPosition = tailPosition;
            while (source.step(tailIndex).x() > 0)
            {
                do
                {
                    tailPosition += source.step(tailIndex);
                    tailIndex++;
                    if (tailIndex == length)
                    {
                        tailIndex = 0;
                    }
                }
                while (tailPosition.x() != chopCoordinate);

                SaveChopFragment(headIndex, headPosition, tailIndex, tailPosition, source, rightFragments);
                while (source.step(tailIndex).x() == 0)
                {
                    tailPosition += source.step(tailIndex);
                    tailIndex++;
                    if (tailIndex == length)
                    {
                        tailIndex = 0;
                    }
                }
                headIndex = tailIndex;
                headPosition = tailPosition;
            }
        }
        while (tailIndex != startIndex);

        SaveChopFragment(headIndex, headPosition, firstIndex, firstPosition, source, leftFragments);
        return true;
    }

    // fpchop.cpp: save_chop_cfragment.
    private static void SaveChopFragment(int headIndex, ICOORD headPosition, int tailIndex,
                                         ICOORD tailPosition, C_OUTLINE source,
                                         List<OutlineFragment> fragments)
    {
        if (tailPosition.x() != headPosition.x() || tailIndex == headIndex)
        {
            throw new InvalidOperationException("Invalid fpchop fragment boundary.");
        }
        int stepCount = tailIndex - headIndex;
        if (stepCount < 0)
        {
            stepCount += source.pathlength();
        }
        int jump = Math.Abs(tailPosition.y() - headPosition.y());
        if (jump == stepCount)
        {
            return;
        }
        List<ICOORD> fragmentSteps = new List<ICOORD>(stepCount);
        int index = headIndex;
        for (int count = 0; count < stepCount; count++)
        {
            fragmentSteps.Add(source.step(index));
            index++;
            if (index == source.pathlength())
            {
                index = 0;
            }
        }
        OutlineFragment head = new OutlineFragment(headPosition, tailPosition, fragmentSteps);
        OutlineFragment tail = new OutlineFragment(head);
        head.OtherEnd = tail;
        tail.OtherEnd = head;
        AddFragmentOrdered(head, fragments);
        AddFragmentOrdered(tail, fragments);
    }

    // fpchop.cpp: add_frag_to_list.
    private static void AddFragmentOrdered(OutlineFragment fragment, List<OutlineFragment> fragments)
    {
        int index = 0;
        while (index < fragments.Count)
        {
            OutlineFragment current = fragments[index];
            if (current.YCoord > fragment.YCoord ||
                (current.YCoord == fragment.YCoord && fragment.OtherEnd!.YCoord < fragment.YCoord))
            {
                fragments.Insert(index, fragment);
                return;
            }
            index++;
        }
        fragments.Add(fragment);
    }

    // fpchop.cpp: close_chopped_cfragments.
    private static void CloseChoppedFragments(List<OutlineFragment> fragments,
                                              List<C_OUTLINE> children,
                                              float pitchError,
                                              List<C_OUTLINE> destination)
    {
        while (fragments.Count != 0)
        {
            if (fragments.Count < 2)
            {
                throw new InvalidOperationException("Unpaired fpchop outline fragment.");
            }
            OutlineFragment bottom = fragments[0];
            fragments.RemoveAt(0);
            int topIndex = 0;
            OutlineFragment top = fragments[topIndex];
            if ((bottom.Steps == null && top.Steps == null) ||
                (bottom.Steps != null && top.Steps != null))
            {
                if (fragments.Count > 1 && fragments[1].YCoord == top.YCoord)
                {
                    topIndex = 1;
                    top = fragments[topIndex];
                }
            }
            fragments.RemoveAt(topIndex);

            C_OUTLINE? outline = JoinChoppedFragments(bottom, top);
            if (outline == null)
            {
                continue;
            }

            for (int childIndex = 0; childIndex < children.Count;)
            {
                C_OUTLINE child = children[childIndex];
                if (child < outline)
                {
                    children.RemoveAt(childIndex);
                    C_OUTLINE_IT childIterator = new C_OUTLINE_IT(outline.child());
                    childIterator.AddToEnd(child);
                }
                else
                {
                    childIndex++;
                }
            }
            if (outline.bounding_box().width() > pitchError)
            {
                destination.Add(outline);
            }
        }
        destination.AddRange(children);
        children.Clear();
    }

    // fpchop.cpp: join_chopped_fragments.
    private static C_OUTLINE? JoinChoppedFragments(OutlineFragment bottom, OutlineFragment top)
    {
        if (ReferenceEquals(bottom.OtherEnd, top))
        {
            OutlineFragment source = bottom.Steps == null ? top : bottom;
            return source.Close();
        }

        if (bottom.Steps == null)
        {
            JoinSegments(bottom.OtherEnd!, top);
        }
        else
        {
            JoinSegments(top.OtherEnd!, bottom);
        }
        OutlineFragment topOther = top.OtherEnd!;
        OutlineFragment bottomOther = bottom.OtherEnd!;
        topOther.OtherEnd = bottomOther;
        bottomOther.OtherEnd = topOther;
        return null;
    }

    // fpchop.cpp: join_segments.
    private static void JoinSegments(OutlineFragment bottom, OutlineFragment top)
    {
        if (bottom.End.x() != top.Start.x())
        {
            throw new InvalidOperationException("fpchop fragment endpoints do not share a cut line.");
        }
        int fakeCount = top.Start.y() - bottom.End.y();
        short verticalStep = fakeCount < 0 ? (short)-1 : (short)1;
        fakeCount = Math.Abs(fakeCount);
        List<ICOORD> joined = new List<ICOORD>(bottom.Steps!.Count + fakeCount + top.Steps!.Count);
        joined.AddRange(bottom.Steps);
        for (int index = 0; index < fakeCount; index++)
        {
            joined.Add(new ICOORD(0, verticalStep));
        }
        joined.AddRange(top.Steps);
        bottom.Steps = joined;
        bottom.End = top.End;
        bottom.OtherEnd!.End = top.End;
    }

    private sealed class OutlineFragment
    {
        internal ICOORD Start;
        internal ICOORD End;
        internal List<ICOORD>? Steps;
        internal OutlineFragment? OtherEnd;
        internal short YCoord;

        internal OutlineFragment(ICOORD start, ICOORD end, List<ICOORD> steps)
        {
            Start = start;
            End = end;
            Steps = steps;
            YCoord = start.y();
        }

        // fpchop.cpp: the paired endpoint-only C_OUTLINE_FRAG constructor.
        internal OutlineFragment(OutlineFragment head)
        {
            Start = head.Start;
            End = head.End;
            YCoord = head.End.y();
            Steps = null;
            OtherEnd = head;
        }

        // fpchop.cpp: C_OUTLINE_FRAG::close.
        internal C_OUTLINE? Close()
        {
            if (Start.x() != End.x())
            {
                throw new InvalidOperationException("fpchop fragment is not on a vertical cut.");
            }
            int fakeCount = Start.y() - End.y();
            short verticalStep = fakeCount < 0 ? (short)-1 : (short)1;
            fakeCount = Math.Abs(fakeCount);
            int oldStepCount = Steps!.Count;
            if (oldStepCount + fakeCount > C_OUTLINE.kMaxOutlineLength)
            {
                return null;
            }
            List<ICOORD> closed = new List<ICOORD>(oldStepCount + fakeCount);
            closed.AddRange(Steps);
            for (int index = 0; index < fakeCount; index++)
            {
                closed.Add(new ICOORD(0, verticalStep));
            }
            return new C_OUTLINE(Start, closed);
        }
    }
}
