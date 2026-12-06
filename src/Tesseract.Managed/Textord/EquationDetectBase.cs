// Port of Tesseract 5.5.5 src/textord/equationdetectbase.h and equationdetectbase.cpp:
// the abstract EquationDetectBase contract.
//
// Not ported, and why:
// - The destructor: managed objects are collected.
// - RenderSpecialText: it is a debug drawing function that uses Leptonica drawing and is not part of
//   the OCR result path.
// - ColPartitionGrid and ColPartitionSet are opaque M4.10/M4.11 dependencies. The empty type shells
//   below preserve the upstream abstract method signatures until those milestones port the classes.

using Tesseract.CCStruct;

namespace Tesseract.Textord;

/// <summary>Base contract for equation detection (equationdetectbase.h: EquationDetectBase).</summary>
internal abstract class EquationDetectBase
{
    // equationdetectbase.h: EquationDetectBase::EquationDetectBase.
    internal EquationDetectBase()
    {
    }

    // equationdetectbase.h: EquationDetectBase::LabelSpecialText.
    // Labels the blobs to process as BSTT_NONE; other blobs should be BSTT_SKIP.
    internal abstract int LabelSpecialText(TO_BLOCK? to_block);

    // equationdetectbase.h: EquationDetectBase::FindEquationParts.
    // Finds possible equation partitions after special-text labels have been set. best_columns is
    // an existing array indexed by grid row, not an output pointer to a replacement array.
    internal abstract int FindEquationParts(ColPartitionGrid? part_grid, ColPartitionSet?[]? best_columns);
}

// colpartitiongrid.h: ColPartitionGrid. Opaque type shell until M4.10.
internal sealed class ColPartitionGrid
{
}

// colpartitionset.h: ColPartitionSet. Opaque type shell until M4.11.
internal sealed class ColPartitionSet
{
}
