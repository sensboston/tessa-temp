// Port of Tesseract 5.5.5 src/textord/tabvector.h and tabvector.cpp, PARTIAL.
//
// M4.2 (alignedblob) needs the part of TabVector that AlignedBlob::FindVerticalAlignment calls, and
// it is ported here. M4.4 (tabvector) completes this file. Ported now:
// - TabAlignment (tabvector.h);
// - the constructor from a list of boxes, FitVector, Fit (both branches, as upstream);
// - BoxCount, IsLeftTab, IsRightTab, IsRagged, SortKey, XAtY (both overloads), the accessors used
//   by AlignedBlob and the tests (startpt, endpt, extended_ymin, sort_key, mean_width,
//   intersects_other_lines, boxes).
// Ported in M4.4: ragged construction, shallow copy, box extension, endpoint updates, rotation,
// reflection, overlap helpers, partner storage, TabConstraint endpoint grouping, and basic similarity
// and merge operations.
// Not yet ported: Evaluate and FitAndEvaluateIfNeeded (require TabFind), VerticalTextlinePartner
// (requires statistics and region-type behavior not yet present), grid-aware ragged merge obstacle
// searches, column-partition-dependent helpers, debug output, and ownership-oriented Delete.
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
    private bool needs_refit_;
    private bool needs_evaluation_;
    private ConsList<TabConstraint>? top_constraints_;
    private ConsList<TabConstraint>? bottom_constraints_;
    private TabAlignment alignment_;
    private readonly ConsList<BLOBNBOX> boxes_ = new ConsList<BLOBNBOX>();
    private readonly ConsList<TabVector> partners_ = new ConsList<TabVector>();

    // tabvector.h: TabVector::TabVector(). Empty vector used by geometry-focused operations.
    internal TabVector()
    {
    }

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

    // tabvector.h: TabVector::VOverlap(const TabVector&).
    internal int VOverlap(TabVector other)
    {
        return Math.Min(other.endpt_.y(), endpt_.y()) - Math.Max(other.startpt_.y(), startpt_.y());
    }

    // tabvector.h: TabVector::VOverlap(int, int).
    internal int VOverlap(int top_y, int bottom_y)
    {
        return Math.Min(top_y, (int)endpt_.y()) - Math.Max(bottom_y, (int)startpt_.y());
    }

    // tabvector.cpp: TabVector::XYFlip.
    internal void XYFlip()
    {
        int start_x = startpt_.x();
        int end_x = endpt_.x();
        startpt_.set_x(startpt_.y());
        startpt_.set_y((short)start_x);
        endpt_.set_x(endpt_.y());
        endpt_.set_y((short)end_x);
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

    // tabvector.h: TabVector::IsSeparator.
    internal bool IsSeparator()
    {
        return alignment_ == TabAlignment.TA_SEPARATOR;
    }

    // tabvector.h: TabVector::IsCenterTab.
    internal bool IsCenterTab()
    {
        return alignment_ == TabAlignment.TA_CENTER_JUSTIFIED;
    }

    // tabvector.h: TabVector::IsLeftOf.
    internal bool IsLeftOf(TabVector other)
    {
        return sort_key_ < other.sort_key_;
    }

    // tabvector.h: TabVector::ExtendedOverlap.
    internal int ExtendedOverlap(int top_y, int bottom_y)
    {
        return Math.Min(top_y, extended_ymax_) - Math.Max(bottom_y, extended_ymin_);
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

    // tabvector.h: TabVector::set_extended_ymin.
    internal void set_extended_ymin(int value)
    {
        extended_ymin_ = value;
    }

    // tabvector.h: TabVector::set_extended_ymax.
    internal void set_extended_ymax(int value)
    {
        extended_ymax_ = value;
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
    // tabvector.cpp: TabVector(const TabVector&, TabAlignment, const ICOORD&, BLOBNBOX*).
    // Constructs a ragged vector aligned to a single blob while retaining the source range.
    internal TabVector(TabVector source, TabAlignment alignment, ICOORD vertical_skew, BLOBNBOX blob)
    {
        extended_ymin_ = source.extended_ymin_;
        extended_ymax_ = source.extended_ymax_;
        alignment_ = alignment;
        needs_refit_ = true;
        needs_evaluation_ = true;
        new ConsList<BLOBNBOX>.Iterator(boxes_).AddToEnd(blob);
        TBOX box = blob.bounding_box();
        if (IsLeftTab())
        {
            startpt_ = box.botleft();
            endpt_ = box.topleft();
        }
        else
        {
            startpt_ = box.botright();
            endpt_ = box.topright();
        }
        sort_key_ = SortKey(vertical_skew, (startpt_.x() + endpt_.x()) / 2,
                            (startpt_.y() + endpt_.y()) / 2);
    }

    // tabvector.cpp: TabVector::ShallowCopy.
    // Copies geometric attributes only; boxes and relationships are deliberately not copied.
    internal TabVector ShallowCopy()
    {
        TabVector copy = new TabVector(extended_ymin_, extended_ymax_, alignment_,
                                       new ConsList<BLOBNBOX>());
        copy.startpt_ = startpt_;
        copy.endpt_ = endpt_;
        copy.intersects_other_lines_ = intersects_other_lines_;
        return copy;
    }

    // tabvector.cpp: TabVector::ExtendToBox.
    // Adds a blob in bottom-to-top order unless it is already present.
    internal void ExtendToBox(BLOBNBOX new_blob)
    {
        TBOX new_box = new_blob.bounding_box();
        ConsList<BLOBNBOX>.Iterator it = new ConsList<BLOBNBOX>.Iterator(boxes_);
        if (!it.Empty())
        {
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                BLOBNBOX blob = it.Data();
                TBOX box = blob.bounding_box();
                if (blob == new_blob)
                {
                    return;
                }
                if (box.top() >= new_box.top())
                {
                    it.AddBeforeStayPut(new_blob);
                    needs_refit_ = true;
                    return;
                }
            }
        }
        it.AddToEnd(new_blob);
        needs_refit_ = true;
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
        if ((dy < 0 && Math.Abs(dy) > Math.Abs(dx)) ||
            (dx < 0 && Math.Abs(dx) > Math.Abs(dy)))
        {
            ICOORD temporary = startpt_;
            startpt_ = endpt_;
            endpt_ = temporary;
        }
    }

    // tabvector.h: TabVector::Freeze.
    internal void Freeze()
    {
        boxes_.ShallowClear();
        needs_refit_ = false;
        needs_evaluation_ = false;
    }

    // tabvector.h: TabVector::needs_refit.
    internal bool needs_refit()
    {
        return needs_refit_;
    }

    // tabvector.h: TabVector::needs_evaluation.
    internal bool needs_evaluation()
    {
        return needs_evaluation_;
    }

    // tabvector.h: TabVector::set_top_constraints.
    internal void set_top_constraints(ConsList<TabConstraint>? constraints)
    {
        top_constraints_ = constraints;
    }

    // tabvector.h: TabVector::set_bottom_constraints.
    internal void set_bottom_constraints(ConsList<TabConstraint>? constraints)
    {
        bottom_constraints_ = constraints;
    }

    // tabvector.cpp: TabVector::SetupConstraints.
    internal void SetupConstraints()
    {
        TabConstraint.CreateConstraint(this, false);
        TabConstraint.CreateConstraint(this, true);
    }

    // tabvector.cpp: TabVector::SetupPartnerConstraints().
    internal void SetupPartnerConstraints()
    {
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(partners_);
        TabVector? previous = null;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TabVector partner = it.Data();
            if (partner.top_constraints_ == null || partner.bottom_constraints_ == null)
            {
                continue;
            }
            if (previous == null)
            {
                if (TabConstraint.CompatibleConstraints(bottom_constraints_, partner.bottom_constraints_))
                {
                    TabConstraint.MergeConstraints(bottom_constraints_!, partner.bottom_constraints_!);
                }
            }
            else if (TabConstraint.CompatibleConstraints(previous.top_constraints_, partner.bottom_constraints_))
            {
                TabConstraint.MergeConstraints(previous.top_constraints_!, partner.bottom_constraints_!);
            }
            previous = partner;
            if (it.AtLast() &&
                TabConstraint.CompatibleConstraints(top_constraints_, partner.top_constraints_))
            {
                TabConstraint.MergeConstraints(top_constraints_!, partner.top_constraints_!);
            }
        }
    }

    // tabvector.cpp: TabVector::SetupPartnerConstraints(TabVector*).
    internal void SetupPartnerConstraints(TabVector partner)
    {
        if (TabConstraint.CompatibleConstraints(bottom_constraints_, partner.bottom_constraints_))
        {
            TabConstraint.MergeConstraints(bottom_constraints_!, partner.bottom_constraints_!);
        }
        if (TabConstraint.CompatibleConstraints(top_constraints_, partner.top_constraints_))
        {
            TabConstraint.MergeConstraints(top_constraints_!, partner.top_constraints_!);
        }
    }

    // tabvector.cpp: TabVector::ApplyConstraints.
    internal void ApplyConstraints()
    {
        if (top_constraints_ != null)
        {
            TabConstraint.ApplyConstraints(top_constraints_);
        }
        if (bottom_constraints_ != null)
        {
            TabConstraint.ApplyConstraints(bottom_constraints_);
        }
    }

    // tabvector.h: TabVector::set_alignment.
    internal void set_alignment(TabAlignment value)
    {
        alignment_ = value;
    }

    // tabvector.h: TabVector::alignment.
    internal TabAlignment alignment()
    {
        return alignment_;
    }

    // tabvector.h: TabVector::partners.
    internal ConsList<TabVector> partners()
    {
        return partners_;
    }

    // tabvector.cpp: TabVector::AddPartner.
    internal void AddPartner(TabVector partner)
    {
        if (IsSeparator() || partner.IsSeparator())
        {
            return;
        }
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(partners_);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            if (it.Data() == partner)
            {
                return;
            }
        }
        it.AddToEnd(partner);
    }

    // tabvector.cpp: TabVector::IsAPartner.
    internal bool IsAPartner(TabVector other)
    {
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(partners_);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            if (it.Data() == other)
            {
                return true;
            }
        }
        return false;
    }

    // tabvector.h: TabVector::Partnerless.
    internal bool Partnerless()
    {
        return partners_.Empty();
    }

    // tabvector.cpp: TabVector::GetSinglePartner.
    internal TabVector? GetSinglePartner()
    {
        if (partners_.Length() != 1)
        {
            return null;
        }
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(partners_);
        return it.Data();
    }

    // tabvector.cpp: TabVector::SimilarTo.
    // Checks alignment side, extended overlap, and the upstream aligned/ragged distance tolerance.
    internal bool SimilarTo(ICOORD vertical, TabVector other)
    {
        if (!((IsRightTab() && other.IsRightTab()) || (IsLeftTab() && other.IsLeftTab())))
        {
            return false;
        }
        if (ExtendedOverlap(other.extended_ymax_, other.extended_ymin_) < 0)
        {
            return false;
        }
        int scale = Math.Abs((int)vertical.y());
        if (scale == 0)
        {
            scale = 1;
        }
        if (sort_key_ + 10 * scale >= other.sort_key_ &&
            sort_key_ - 10 * scale <= other.sort_key_)
        {
            return true;
        }
        if (!IsRagged() || !other.IsRagged() ||
            sort_key_ + 50 * scale < other.sort_key_ ||
            sort_key_ - 50 * scale > other.sort_key_)
        {
            return false;
        }
        // A null grid in upstream means there are no further obstacles to test.
        return true;
    }

    // tabvector.cpp: TabVector::MergeSimilarTabVectors.
    // Merges adjacent vectors when their side, extent and distance satisfy SimilarTo.
    internal static void MergeSimilarTabVectors(ICOORD vertical, ConsList<TabVector> vectors)
    {
        ConsList<TabVector>.Iterator first = new ConsList<TabVector>.Iterator(vectors);
        for (first.MarkCyclePt(); !first.CycledList(); first.Forward())
        {
            ConsList<TabVector>.Iterator second = new ConsList<TabVector>.Iterator(first);
            second.Forward();
            while (!second.AtFirst())
            {
                TabVector candidate = second.Data();
                if (candidate.SimilarTo(vertical, first.Data()))
                {
                    TabVector removed = first.Data();
                    first.Extract();
                    candidate.MergeWith(vertical, removed);
                    break;
                }
                second.Forward();
            }
        }
    }

    // tabvector.cpp: TabVector::Delete.
    // Removes this vector from reciprocal partner lists, optionally replacing it with another vector.
    internal void Delete(TabVector? replacement)
    {
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(partners_);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TabVector partner = it.Data();
            bool already_has_replacement = replacement != null && partner.IsAPartner(replacement);
            ConsList<TabVector>.Iterator partner_it = new ConsList<TabVector>.Iterator(partner.partners_);
            for (partner_it.MarkCyclePt(); !partner_it.CycledList(); partner_it.Forward())
            {
                if (partner_it.Data() == this)
                {
                    partner_it.Extract();
                    if (replacement != null && !already_has_replacement)
                    {
                        partner_it.AddBeforeStayPut(replacement);
                    }
                }
            }
            if (replacement != null && !already_has_replacement)
            {
                replacement.AddPartner(partner);
            }
        }
        partners_.ShallowClear();
        boxes_.ShallowClear();
    }

    // tabvector.cpp: TabVector::MergeWith.
    // Merges ordered box lists, refits in parallel, and transfers partner references.
    internal void MergeWith(ICOORD vertical, TabVector other)
    {
        extended_ymin_ = Math.Min(extended_ymin_, other.extended_ymin_);
        extended_ymax_ = Math.Max(extended_ymax_, other.extended_ymax_);
        if (other.IsRagged())
        {
            alignment_ = other.alignment_;
        }
        ConsList<BLOBNBOX>.Iterator other_it = new ConsList<BLOBNBOX>.Iterator(other.boxes_);
        for (other_it.MarkCyclePt(); !other_it.CycledList(); other_it.Forward())
        {
            ExtendToBox(other_it.Data());
        }
        Fit(vertical, true);
        ConsList<TabVector>.Iterator partner_it = new ConsList<TabVector>.Iterator(other.partners_);
        for (partner_it.MarkCyclePt(); !partner_it.CycledList(); partner_it.Forward())
        {
            TabVector partner = partner_it.Data();
            AddPartner(partner);
            ConsList<TabVector>.Iterator reverse_it = new ConsList<TabVector>.Iterator(partner.partners_);
            for (reverse_it.MarkCyclePt(); !reverse_it.CycledList(); reverse_it.Forward())
            {
                if (reverse_it.Data() == other)
                {
                    reverse_it.Extract();
                    partner.AddPartner(this);
                    break;
                }
            }
        }
        other.partners_.ShallowClear();
        other.boxes_.ShallowClear();
        other.needs_refit_ = false;
    }

}

// tabvector.h: TabConstraint. Maintains compatible vertical bounds for vector endpoints.
internal sealed class TabConstraint
{
    private readonly TabVector vector_;
    private readonly bool is_top_;
    private readonly int y_min_;
    private readonly int y_max_;

    // tabvector.cpp: TabConstraint::TabConstraint.
    private TabConstraint(TabVector vector, bool is_top)
    {
        vector_ = vector;
        is_top_ = is_top;
        y_min_ = is_top ? vector.endpt().y() : vector.extended_ymin();
        y_max_ = is_top ? vector.extended_ymax() : vector.startpt().y();
    }

    // tabvector.cpp: TabConstraint::CreateConstraint.
    internal static void CreateConstraint(TabVector vector, bool is_top)
    {
        ConsList<TabConstraint> list = new ConsList<TabConstraint>();
        new ConsList<TabConstraint>.Iterator(list).AddToEnd(new TabConstraint(vector, is_top));
        if (is_top)
        {
            vector.set_top_constraints(list);
        }
        else
        {
            vector.set_bottom_constraints(list);
        }
    }

    // tabvector.cpp: TabConstraint::CompatibleConstraints.
    internal static bool CompatibleConstraints(ConsList<TabConstraint>? first,
                                               ConsList<TabConstraint>? second)
    {
        if (first == null || second == null || first == second)
        {
            return false;
        }
        int min = int.MinValue;
        int max = int.MaxValue;
        GetConstraints(first, ref min, ref max);
        GetConstraints(second, ref min, ref max);
        return max >= min;
    }

    // tabvector.cpp: TabConstraint::MergeConstraints.
    internal static void MergeConstraints(ConsList<TabConstraint> first,
                                          ConsList<TabConstraint> second)
    {
        if (first == second)
        {
            return;
        }
        ConsList<TabConstraint>.Iterator it = new ConsList<TabConstraint>.Iterator(second);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TabConstraint constraint = it.Data();
            if (constraint.is_top_)
            {
                constraint.vector_.set_top_constraints(first);
            }
            else
            {
                constraint.vector_.set_bottom_constraints(first);
            }
        }
        new ConsList<TabConstraint>.Iterator(first).AddListAfter(second);
        second.ShallowClear();
    }

    // tabvector.cpp: TabConstraint::ApplyConstraints.
    internal static void ApplyConstraints(ConsList<TabConstraint> constraints)
    {
        int min = int.MinValue;
        int max = int.MaxValue;
        GetConstraints(constraints, ref min, ref max);
        int y = (min + max) / 2;
        ConsList<TabConstraint>.Iterator it = new ConsList<TabConstraint>.Iterator(constraints);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TabConstraint constraint = it.Data();
            if (constraint.is_top_)
            {
                constraint.vector_.SetYEnd(y);
                constraint.vector_.set_top_constraints(null);
            }
            else
            {
                constraint.vector_.SetYStart(y);
                constraint.vector_.set_bottom_constraints(null);
            }
        }
        constraints.ShallowClear();
    }

    // tabvector.cpp: TabConstraint::GetConstraints.
    private static void GetConstraints(ConsList<TabConstraint> constraints,
                                       ref int min, ref int max)
    {
        ConsList<TabConstraint>.Iterator it = new ConsList<TabConstraint>.Iterator(constraints);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TabConstraint constraint = it.Data();
            min = Math.Max(min, constraint.y_min_);
            max = Math.Min(max, constraint.y_max_);
        }
    }
}
