// Port of Tesseract 5.5.5 src/textord/tabvector.h and tabvector.cpp, PARTIAL.
//
// M4.2 (alignedblob) needs the part of TabVector that AlignedBlob::FindVerticalAlignment calls, and
// it is ported here. M4.4 (tabvector) completes this file. Ported now:
// - TabAlignment (tabvector.h);
// - the constructor from a list of boxes, FitVector, Fit (both branches, as upstream);
// - BoxCount, IsLeftTab, IsRightTab, IsRagged, SortKey, XAtY (both overloads), the accessors used
//   by AlignedBlob and the tests (startpt, endpt, extended_ymin, sort_key, mean_width,
//   intersects_other_lines, boxes).
// Not ported yet (M4.4): the partners and constraints (TabVector_LIST, TabConstraint, top and
// bottom constraints), percent_score_, needs_evaluation_, Evaluate, partner merge functions, the
// ragged copy constructor, Delete, Print, Debug and Display. ExtendToBox, SetYStart, SetYEnd,
// Rotate, ShallowCopy, Freeze, XYFlip and ReflectInYAxis are ported.
//
// Notes on fidelity:
// - BLOBNBOX_CLIST is ConsList<BLOBNBOX>; boxes_ is that list.
// - FitVector returns null when Fit fails. Upstream dereferences that pointer in
//   AlignedBlob::FindVerticalAlignment; the port checks it instead (see AlignedBlob.cs).

using System;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Textord;

// tabvector.h: TabAlignment. The alignment type that a tab vector represents.
// Keep this enum synced with kAlignmentNames in tabvector.cpp.
internal enum TabAlignment
{
    TA_LEFT_ALIGNED,
    TA_LEFT_RAGGED,
    TA_CENTER_JUSTIFIED,
    TA_RIGHT_ALIGNED,
    TA_RIGHT_RAGGED,
    TA_SEPARATOR,
    TA_COUNT,
}

// tabvector.h: TabVector (partial, see the header of this file).
// Class to hold information about a single vector that represents a tab stop or a rule line.
internal sealed class TabVector
{
    private ICOORD startpt_;
    private ICOORD endpt_;
    private int extended_ymin_;
    private int extended_ymax_;
    private int sort_key_;
    private int mean_width_;
    private bool intersects_other_lines_;
    private TabAlignment alignment_;
    private bool needs_refit_;
    private readonly ConsList<BLOBNBOX> boxes_ = new ConsList<BLOBNBOX>();

    // tabvector.cpp: TabVector::TabVector(int extended_ymin, int extended_ymax,
    // TabAlignment alignment, BLOBNBOX_CLIST *boxes). The list of boxes is moved, not copied.
    private TabVector(int extended_ymin, int extended_ymax, TabAlignment alignment, ConsList<BLOBNBOX> boxes)
    {
        extended_ymin_ = extended_ymin;
        extended_ymax_ = extended_ymax;
        sort_key_ = 0;
        mean_width_ = 0;
        alignment_ = alignment;
        ConsList<BLOBNBOX>.Iterator it = new ConsList<BLOBNBOX>.Iterator(boxes_);
        it.AddListAfter(boxes);
    }

    // tabvector.h: TabVector::TabVector.
    internal TabVector()
    {
    }

    // tabvector.cpp: TabVector::ShallowCopy.
    internal TabVector ShallowCopy()
    {
        TabVector copy = new TabVector();
        copy.startpt_ = startpt_;
        copy.endpt_ = endpt_;
        copy.alignment_ = alignment_;
        copy.extended_ymax_ = extended_ymax_;
        copy.extended_ymin_ = extended_ymin_;
        copy.intersects_other_lines_ = intersects_other_lines_;
        return copy;
    }

    // tabvector.cpp: TabVector::MergeSimilarTabVectors.
    internal static void MergeSimilarTabVectors(ICOORD vertical, ConsList<TabVector> vectors, BlobGrid? grid)
    {
        const int kSimilarVectorDist = 10;
        const int kSimilarRaggedDist = 50;
        ConsList<TabVector>.Iterator it1 = new ConsList<TabVector>.Iterator(vectors);
        for (it1.MarkCyclePt(); !it1.CycledList(); it1.Forward())
        {
            TabVector v1 = it1.Data();
            ConsList<TabVector>.Iterator it2 = new ConsList<TabVector>.Iterator(it1);
            it2.Forward();
            for (; !it2.AtFirst(); it2.Forward())
            {
                TabVector v2 = it2.Data();
                if (v2.SimilarTo(vertical, v1, grid, kSimilarVectorDist, kSimilarRaggedDist))
                {
                    v2.MergeWith(vertical, it1.Extract()!);
                    break;
                }
            }
        }
    }

    // tabvector.cpp: TabVector::SimilarTo.
    private bool SimilarTo(ICOORD vertical, TabVector other, BlobGrid? grid,
                           int similar_vector_dist, int similar_ragged_dist)
    {
        if ((IsRightTab() && other.IsRightTab()) || (IsLeftTab() && other.IsLeftTab()))
        {
            if (ExtendedOverlap(other.extended_ymax_, other.extended_ymin_) < 0)
            {
                return false;
            }
            int v_scale = Math.Abs(vertical.y());
            if (v_scale == 0)
            {
                v_scale = 1;
            }
            if (sort_key_ + similar_vector_dist * v_scale >= other.sort_key_ &&
                sort_key_ - similar_vector_dist * v_scale <= other.sort_key_)
            {
                return true;
            }
            if (!IsRagged() || !other.IsRagged() ||
                sort_key_ + similar_ragged_dist * v_scale < other.sort_key_ ||
                sort_key_ - similar_ragged_dist * v_scale > other.sort_key_)
            {
                return false;
            }
            if (grid == null)
            {
                return true;
            }
            TabVector mover = IsRightTab() && sort_key_ < other.sort_key_ ? this : other;
            int top_y = mover.endpt_.y();
            int bottom_y = mover.startpt_.y();
            int left = Math.Min(mover.XAtY(top_y), mover.XAtY(bottom_y));
            int right = Math.Max(mover.XAtY(top_y), mover.XAtY(bottom_y));
            int shift = Math.Abs(sort_key_ - other.sort_key_) / v_scale;
            if (IsRightTab())
            {
                right += shift;
            }
            else
            {
                left -= shift;
            }
            GridSearch<BLOBNBOX> vsearch = new GridSearch<BLOBNBOX>(grid);
            vsearch.StartVerticalSearch(left, right, top_y);
            BLOBNBOX? blob;
            while ((blob = vsearch.NextVerticalSearch(true)) != null)
            {
                TBOX box = blob.bounding_box();
                if (box.top() > bottom_y)
                {
                    return true;
                }
                if (box.bottom() < top_y)
                {
                    continue;
                }
                int left_at_box = XAtY(box.bottom());
                int right_at_box = left_at_box;
                if (IsRightTab())
                {
                    right_at_box += shift;
                }
                else
                {
                    left_at_box -= shift;
                }
                if (Math.Min(right_at_box, box.right()) > Math.Max(left_at_box, box.left()))
                {
                    return false;
                }
            }
            return true;
        }
        return false;
    }

    // tabvector.h: TabVector::ExtendedOverlap.
    private int ExtendedOverlap(int top_y, int bottom_y)
    {
        return Math.Min(top_y, extended_ymax_) - Math.Max(bottom_y, extended_ymin_);
    }

    // tabvector.cpp: TabVector::MergeWith.
    private void MergeWith(ICOORD vertical, TabVector other)
    {
        extended_ymin_ = Math.Min(extended_ymin_, other.extended_ymin_);
        extended_ymax_ = Math.Max(extended_ymax_, other.extended_ymax_);
        if (other.IsRagged())
        {
            alignment_ = other.alignment_;
        }
        ConsList<BLOBNBOX>.Iterator it1 = new ConsList<BLOBNBOX>.Iterator(boxes_);
        ConsList<BLOBNBOX>.Iterator it2 = new ConsList<BLOBNBOX>.Iterator(other.boxes_);
        while (!it2.Empty())
        {
            BLOBNBOX bbox2 = it2.Extract()!;
            it2.Forward();
            TBOX box2 = bbox2.bounding_box();
            BLOBNBOX bbox1 = it1.Data();
            TBOX box1 = bbox1.bounding_box();
            while (box1.bottom() < box2.bottom() && !it1.AtLast())
            {
                it1.Forward();
                bbox1 = it1.Data();
                box1 = bbox1.bounding_box();
            }
            if (box1.bottom() < box2.bottom())
            {
                it1.AddToEnd(bbox2);
            }
            else if (bbox1 != bbox2)
            {
                it1.AddBeforeStayPut(bbox2);
            }
        }
        Fit(vertical, true);
        other.boxes_.ShallowClear();
    }

    // tabvector.h: TabVector::set_startpt.
    internal void set_startpt(ICOORD point)
    {
        startpt_ = point;
    }

    // tabvector.h: TabVector::set_endpt.
    internal void set_endpt(ICOORD point)
    {
        endpt_ = point;
    }

    // tabvector.h: TabVector::VOverlap.
    internal int VOverlap(int top_y, int bottom_y)
    {
        return Math.Min(top_y, endpt_.y()) - Math.Max(bottom_y, startpt_.y());
    }

    // tabvector.cpp: TabVector::SetYStart.
    internal void SetYStart(int start_y)
    {
        startpt_.set_x((short)XAtY(start_y));
        startpt_.set_y((short)start_y);
    }

    // tabvector.cpp: TabVector::SetYEnd.
    internal void SetYEnd(int end_y)
    {
        endpt_.set_x((short)XAtY(end_y));
        endpt_.set_y((short)end_y);
    }

    // tabvector.cpp: TabVector::Rotate.
    internal void Rotate(FCOORD rotation)
    {
        startpt_.rotate(rotation);
        endpt_.rotate(rotation);
        int dx = endpt_.x() - startpt_.x();
        int dy = endpt_.y() - startpt_.y();
        if ((dy < 0 && Math.Abs(dy) > Math.Abs(dx)) || (dx < 0 && Math.Abs(dx) > Math.Abs(dy)))
        {
            (startpt_, endpt_) = (endpt_, startpt_);
        }
    }

    // tabvector.h: TabVector::Freeze.
    internal void Freeze()
    {
        boxes_.ShallowClear();
    }

    // tabvector.h: TabVector::XYFlip.
    internal void XYFlip()
    {
        int x = startpt_.y();
        startpt_.set_y((short)startpt_.x());
        startpt_.set_x((short)x);
        x = endpt_.y();
        endpt_.set_y((short)endpt_.x());
        endpt_.set_x((short)x);
    }

    // tabvector.h: TabVector::ReflectInYAxis.
    internal void ReflectInYAxis()
    {
        startpt_.set_x((short)-startpt_.x());
        endpt_.set_x((short)-endpt_.x());
        sort_key_ = -sort_key_;
        if (alignment_ == TabAlignment.TA_LEFT_ALIGNED)
        {
            alignment_ = TabAlignment.TA_RIGHT_ALIGNED;
        }
        else if (alignment_ == TabAlignment.TA_RIGHT_ALIGNED)
        {
            alignment_ = TabAlignment.TA_LEFT_ALIGNED;
        }
        if (alignment_ == TabAlignment.TA_LEFT_RAGGED)
        {
            alignment_ = TabAlignment.TA_RIGHT_RAGGED;
        }
        else if (alignment_ == TabAlignment.TA_RIGHT_RAGGED)
        {
            alignment_ = TabAlignment.TA_LEFT_RAGGED;
        }
    }

    // tabvector.cpp: TabVector::ExtendToBox.
    internal void ExtendToBox(BLOBNBOX new_blob)
    {
        TBOX new_box = new_blob.bounding_box();
        ConsList<BLOBNBOX>.Iterator it = new ConsList<BLOBNBOX>.Iterator(boxes_);
        if (!it.Empty())
        {
            BLOBNBOX blob = it.Data();
            TBOX box = blob.bounding_box();
            while (!it.AtLast() && box.top() <= new_box.top())
            {
                if (blob == new_blob)
                {
                    return;
                }
                it.Forward();
                blob = it.Data();
                box = blob.bounding_box();
            }
            if (box.top() >= new_box.top())
            {
                it.AddBeforeStayPut(new_blob);
                needs_refit_ = true;
                return;
            }
        }
        needs_refit_ = true;
        it.AddAfterStayPut(new_blob);
    }

    // tabvector.cpp: TabVector::FitVector.
    // Public factory to build a TabVector from a list of boxes.
    // The TabVector will be of the given alignment type.
    // The input vertical vector is used in fitting, and the output
    // vertical_x, vertical_y have the resulting line vector added to them
    // if the alignment is not ragged.
    // The extended_start_y and extended_end_y are the maximum possible
    // extension to the line segment that can be used to align with others.
    // The input CLIST of BLOBNBOX good_points is consumed and taken over.
    internal static TabVector? FitVector(TabAlignment alignment, ICOORD vertical, int extended_start_y,
                                         int extended_end_y, ConsList<BLOBNBOX> good_points,
                                         ref int vertical_x, ref int vertical_y)
    {
        TabVector vector = new TabVector(extended_start_y, extended_end_y, alignment, good_points);
        if (!vector.Fit(vertical, false))
        {
            return null;
        }
        if (!vector.IsRagged())
        {
            vertical = vector.endpt_ - vector.startpt_;
            int weight = vector.BoxCount();
            // The totals only encode a direction, but a page with many long lines
            // made of many pieces can overflow them, so stop adding once they are
            // full. Otherwise a wrapped total could be scaled to a zero vertical.
            long total_x = vertical_x + (long)vertical.x() * weight;
            long total_y = vertical_y + (long)vertical.y() * weight;
            if (Math.Abs(total_x) <= int.MaxValue && Math.Abs(total_y) <= int.MaxValue)
            {
                vertical_x = (int)total_x;
                vertical_y = (int)total_y;
            }
        }
        return vector;
    }

    // tabvector.cpp: TabVector::Fit.
    // Fits the vector to the boxes. Returns false if the vector cannot be fitted.
    internal bool Fit(ICOORD vertical, bool force_parallel)
    {
        if (boxes_.Empty())
        {
            // Don't refit something with no boxes, as that only happens
            // in Evaluate, and we don't want to end up with a zero vector.
            if (!force_parallel)
            {
                return false;
            }
            // If we are forcing parallel, then we just need to set the sort_key_.
            ICOORD midpt = startpt_ + endpt_;
            midpt = midpt / 2;
            sort_key_ = SortKey(vertical, midpt.x(), midpt.y());
            return startpt_.y() != endpt_.y();
        }
        if (!force_parallel && !IsRagged())
        {
            // Use a fitted line as the vertical.
            DetLineFit linepoints = new DetLineFit();
            ConsList<BLOBNBOX>.Iterator fit_it = new ConsList<BLOBNBOX>.Iterator(boxes_);
            // Fit a line to all the boxes in the list.
            for (fit_it.MarkCyclePt(); !fit_it.CycledList(); fit_it.Forward())
            {
                BLOBNBOX bbox = fit_it.Data();
                TBOX box = bbox.bounding_box();
                int x1 = IsRightTab() ? box.right() : box.left();
                ICOORD boxpt = new ICOORD((short)x1, box.bottom());
                linepoints.Add(boxpt);
                if (fit_it.AtLast())
                {
                    ICOORD top_pt = new ICOORD((short)x1, box.top());
                    linepoints.Add(top_pt);
                }
            }
            linepoints.Fit(out startpt_, out endpt_);
            if (startpt_.y() != endpt_.y())
            {
                vertical = endpt_ - startpt_;
            }
        }
        int start_y = startpt_.y();
        int end_y = endpt_.y();
        sort_key_ = IsLeftTab() ? int.MaxValue : -int.MaxValue;
        ConsList<BLOBNBOX>.Iterator it = new ConsList<BLOBNBOX>.Iterator(boxes_);
        // Choose a line parallel to the vertical such that all boxes are on the
        // correct side of it.
        mean_width_ = 0;
        int width_count = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            BLOBNBOX bbox = it.Data();
            TBOX box = bbox.bounding_box();
            mean_width_ += box.width();
            ++width_count;
            int x1 = IsRightTab() ? box.right() : box.left();
            // Test both the bottom and the top, as one will be more extreme, depending
            // on the direction of skew.
            int bottom_y = box.bottom();
            int top_y = box.top();
            int key = SortKey(vertical, x1, bottom_y);
            if (IsLeftTab() == (key < sort_key_))
            {
                sort_key_ = key;
                startpt_ = new ICOORD((short)x1, (short)bottom_y);
            }
            key = SortKey(vertical, x1, top_y);
            if (IsLeftTab() == (key < sort_key_))
            {
                sort_key_ = key;
                startpt_ = new ICOORD((short)x1, (short)top_y);
            }
            if (it.AtFirst())
            {
                start_y = bottom_y;
            }
            if (it.AtLast())
            {
                end_y = top_y;
            }
        }
        if (width_count > 0)
        {
            mean_width_ = (mean_width_ + width_count - 1) / width_count;
        }
        endpt_ = startpt_ + vertical;
        if (start_y != end_y)
        {
            // Set the ends of the vector to fully include the first and last blobs.
            startpt_.set_x((short)XAtY(vertical, sort_key_, start_y));
            startpt_.set_y((short)start_y);
            endpt_.set_x((short)XAtY(vertical, sort_key_, end_y));
            endpt_.set_y((short)end_y);
            return true;
        }
        return false;
    }

    // tabvector.h: TabVector::BoxCount.
    internal int BoxCount()
    {
        return boxes_.Length();
    }

    // tabvector.h: TabVector::IsLeftTab.
    internal bool IsLeftTab()
    {
        return alignment_ == TabAlignment.TA_LEFT_ALIGNED || alignment_ == TabAlignment.TA_LEFT_RAGGED;
    }

    // tabvector.h: TabVector::IsRightTab.
    internal bool IsRightTab()
    {
        return alignment_ == TabAlignment.TA_RIGHT_ALIGNED || alignment_ == TabAlignment.TA_RIGHT_RAGGED;
    }

    // tabvector.h: TabVector::IsRagged.
    internal bool IsRagged()
    {
        return alignment_ == TabAlignment.TA_LEFT_RAGGED || alignment_ == TabAlignment.TA_RIGHT_RAGGED;
    }

    // tabvector.h: TabVector::XAtY (member version).
    internal int XAtY(int y)
    {
        int height = endpt_.y() - startpt_.y();
        if (height != 0)
        {
            return (y - startpt_.y()) * (endpt_.x() - startpt_.x()) / height + startpt_.x();
        }
        return startpt_.x();
    }

    // tabvector.h: TabVector::SortKey.
    internal static int SortKey(ICOORD vertical, int x, int y)
    {
        ICOORD pt = new ICOORD((short)x, (short)y);
        return pt * vertical;
    }

    // tabvector.h: TabVector::XAtY (static version).
    internal static int XAtY(ICOORD vertical, int sort_key, int y)
    {
        if (vertical.y() != 0)
        {
            return (vertical.x() * y + sort_key) / vertical.y();
        }
        return sort_key;
    }

    // Accessors (tabvector.h). The boxes accessor is used by the tests; upstream reads boxes_ directly.
    internal ICOORD startpt()
    {
        return startpt_;
    }

    internal ICOORD endpt()
    {
        return endpt_;
    }

    internal int extended_ymin()
    {
        return extended_ymin_;
    }

    internal int extended_ymax()
    {
        return extended_ymax_;
    }

    internal int sort_key()
    {
        return sort_key_;
    }

    internal int mean_width()
    {
        return mean_width_;
    }

    internal bool intersects_other_lines()
    {
        return intersects_other_lines_;
    }

    internal void set_intersects_other_lines(bool value)
    {
        intersects_other_lines_ = value;
    }

    internal ConsList<BLOBNBOX> boxes()
    {
        return boxes_;
    }
}
