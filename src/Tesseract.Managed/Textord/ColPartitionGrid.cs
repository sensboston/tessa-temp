// Placeholder for Tesseract 5.5.5 src/textord/colpartitiongrid.{h,cpp} (M4.10).
//
// Only the class shell and the members that ColPartition.Blocks.cs calls are declared here. The
// bodies are not ported yet and throw NotImplementedException.

using System;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using ColPartition_CLIST = Tesseract.CCUtil.ConsList<Tesseract.Textord.ColPartition>;
using ColPartition_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.Textord.ColPartition>;

namespace Tesseract.Textord;

// colpartitiongrid.h: ColPartitionGrid.
internal sealed class ColPartitionGrid : BBGrid<ColPartition>
{
    // colpartitiongrid.h: ColPartitionGrid::ColPartitionGrid(int, const ICOORD&, const ICOORD&).
    internal ColPartitionGrid(int gridsize, ICOORD bleft, ICOORD tright)
        : base(gridsize, bleft, tright)
    {
    }

    // colpartitiongrid.cpp: ColPartitionGrid::BestMergeCandidate. Not ported until M4.10.
    internal ColPartition? BestMergeCandidate(ColPartition part, ColPartition_CLIST candidates, bool debug,
                                              Func<ColPartition, ColPartition, bool>? confirm_cb,
                                              out int overlap_increase)
    {
        // M4.10: port the body of ColPartitionGrid::BestMergeCandidate.
        throw new NotImplementedException("ColPartitionGrid::BestMergeCandidate is ported in M4.10.");
    }

    // colpartitiongrid.cpp: ColPartitionGrid::SplitOverlappingPartitions. Not ported until M4.10.
    internal void SplitOverlappingPartitions(ColPartition_LIST big_parts)
    {
        // M4.10: port the body of ColPartitionGrid::SplitOverlappingPartitions.
        throw new NotImplementedException("ColPartitionGrid::SplitOverlappingPartitions is ported in M4.10.");
    }
}
