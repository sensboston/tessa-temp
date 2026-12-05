// Port of unittest/ratngs_test.cc (the kBadCertainty regression test) and unit tests of BLOB_CHOICE,
// WERD_CHOICE and MATRIX with values worked out by hand from ratngs.cpp and matrix.cpp. The
// differential test (RatngsDifferentialTests) compares the same code against the native build.

using System;
using System.Collections.Generic;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Tests.Dict;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;

namespace Tesseract.Tests.CCStruct;

public sealed class RatngsTests
{
    private static UNICHARSET SpaceOnly()
    {
        var unicharset = new UNICHARSET();
        unicharset.unichar_insert(" ");
        return unicharset;
    }

    // ratngs_test.cc: RatngsTest.BadCertaintyIsFinite.
    [Fact]
    public void BadCertaintyIsFinite()
    {
        float bad = WERD_CHOICE.kBadCertainty;
        Assert.True(float.IsFinite(bad));
        // It is a "bad" (very low) certainty, i.e. negative.
        Assert.True(bad < 0.0f);
        Assert.True(bad > float.MinValue);
    }

    // ratngs_test.cc: RatngsTest.BadWordCertaintyIsSummable.
    [Fact]
    public void BadWordCertaintyIsSummable()
    {
        var unicharset = SpaceOnly();
        var bad = new WERD_CHOICE(unicharset);
        bad.make_bad();
        float cert = bad.certainty();
        Assert.True(float.IsFinite(cert));
        Assert.Equal(WERD_CHOICE.kBadRating, bad.rating());

        // Two unclassified words in one row (Textord::CleanupSingleRowResult sums a float per row).
        Assert.True(float.IsFinite(cert + cert));
        Assert.False(float.IsInfinity(cert + cert));

        // Per-word confidence (AllWordConfidences / ChoiceIterator::Confidence).
        Assert.True(float.IsFinite(100.0f + 5.0f * cert));
        Assert.False(float.IsInfinity(100.0f + 5.0f * cert));
    }

    [Fact]
    public void BlobChoiceDefaults()
    {
        var choice = new BLOB_CHOICE();
        Assert.Equal((int)SpecialUnicharCodes.UNICHAR_SPACE, choice.unichar_id());
        Assert.Equal(10.0f, choice.rating());
        Assert.Equal(-1.0f, choice.certainty());
        Assert.Equal(-1, choice.script_id());
        Assert.Equal(-1, choice.fontinfo_id());
        Assert.Equal(-1, choice.fontinfo_id2());
        Assert.Equal(BlobChoiceClassifier.BCC_FAKE, choice.classifier());
        Assert.False(choice.IsClassified());
        Assert.False(choice.IsAdapted());
        Assert.Equal(0, choice.matrix_cell().col);
        Assert.Equal(0, choice.matrix_cell().row);
    }

    [Fact]
    public void BlobChoiceCopyIsIndependentAndUnlinked()
    {
        var list = new BLOB_CHOICE_LIST();
        var it = new BLOB_CHOICE_IT(list);
        var choice = new BLOB_CHOICE(7, 1.5f, -2.5f, 3, 1.0f, 2.0f, 0.25f, BlobChoiceClassifier.BCC_ADAPTED_CLASSIFIER);
        choice.set_matrix_cell(2, 4);
        it.AddToEnd(choice);
        // The copy constructor starts with an empty link, so the copy can be added to a list.
        var copy = new BLOB_CHOICE(choice);
        var other = new BLOB_CHOICE_LIST();
        new BLOB_CHOICE_IT(other).AddToEnd(copy);
        Assert.Equal(7, copy.unichar_id());
        Assert.Equal(4, copy.matrix_cell().row);
        Assert.True(copy.IsAdapted());
        Assert.True(copy.IsClassified());
        copy.set_rating(9.0f);
        Assert.Equal(1.5f, choice.rating());
        BLOB_CHOICE deep = BLOB_CHOICE.deep_copy(choice);
        Assert.Equal(-2.5f, deep.certainty());
        Assert.Equal(0.25f, deep.yshift());
        Assert.Same(choice, Ratngs.FindMatchingChoice(7, list));
        Assert.Null(Ratngs.FindMatchingChoice(8, list));
    }

    [Fact]
    public void PosAndSizeAgreeUsesBaselineAndXHeightOverlap()
    {
        var a = new BLOB_CHOICE(1, 0.0f, 0.0f, 0, 10.0f, 20.0f, 0.0f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
        var b = new BLOB_CHOICE(2, 0.0f, 0.0f, 0, 12.0f, 20.0f, 0.5f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
        // Baseline drift 0.5 <= 0.0625 * 20; overlap 8 / clip(8, 1, 0.125 * 20) = 3.2 >= 0.5.
        Assert.True(a.PosAndSizeAgree(b, 20.0f, false));
        var c = new BLOB_CHOICE(3, 0.0f, 0.0f, 0, 12.0f, 20.0f, 2.0f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
        // Baseline drift 2 > 1.25.
        Assert.False(a.PosAndSizeAgree(c, 20.0f, false));
        var d = new BLOB_CHOICE(4, 0.0f, 0.0f, 0, 30.0f, 40.0f, 0.0f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
        // No overlap: (20 - 30) / 2.5 < 0.5.
        Assert.False(a.PosAndSizeAgree(d, 20.0f, false));
    }

    [Fact]
    public void SortByRatingOrdersByIncreasingRating()
    {
        var low = new BLOB_CHOICE(1, 1.0f, 0.0f, 0, 0.0f, 0.0f, 0.0f, BlobChoiceClassifier.BCC_FAKE);
        var high = new BLOB_CHOICE(2, 2.0f, 0.0f, 0, 0.0f, 0.0f, 0.0f, BlobChoiceClassifier.BCC_FAKE);
        Assert.Equal(-1, BLOB_CHOICE.SortByRating(low, high));
        Assert.Equal(1, BLOB_CHOICE.SortByRating(high, low));
        // Equal ratings give 1, as upstream.
        Assert.Equal(1, BLOB_CHOICE.SortByRating(low, low));
    }

    [Fact]
    public void WordFromStringAndBadWord()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE("eon", u);
        Assert.Equal(3u, word.length());
        Assert.Equal("eon", Encoding.UTF8.GetString(word.unichar_string()));
        Assert.Equal(new byte[] { 1, 1, 1 }, word.unichar_lengths());
        Assert.Equal(0.0f, word.rating());
        Assert.Equal(0.0f, word.certainty());
        Assert.Equal((byte)PermuterType.NO_PERM, word.permuter());
        Assert.Equal(1u, word.state(2));
        Assert.Equal("None", word.permuter_name());
        Assert.Equal("Compound", WERD_CHOICE.permuter_name((byte)PermuterType.COMPOUND_PERM));
        // A character that is not in the unicharset makes the word bad.
        var bad = new WERD_CHOICE("e中", u);
        Assert.True(bad.empty());
        Assert.Equal(WERD_CHOICE.kBadRating, bad.rating());
        Assert.Equal(WERD_CHOICE.kBadCertainty, bad.certainty());
        // A new word has the maximum certainty and no x-height limits.
        var fresh = new WERD_CHOICE(u);
        Assert.Equal(float.MaxValue, fresh.certainty());
        Assert.Equal(0.0f, fresh.min_x_height());
        Assert.Equal(float.MaxValue, fresh.max_x_height());
        Assert.Equal(1.0f, fresh.adjust_factor());
    }

    [Fact]
    public void AppendGrowsAndKeepsRatingSumAndWorstCertainty()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE(u, 0);
        for (int i = 0; i < 20; ++i)
        {
            word.append_unichar_id(3 + (i % 4), 1 + (i % 3), 0.5f, -1.0f - i);
        }
        Assert.Equal(20u, word.length());
        Assert.Equal(10.0f, word.rating());
        Assert.Equal(-20.0f, word.certainty());
        Assert.Equal(-1.0f - 7, word.certainty(7));
        Assert.Equal(2u, word.state(1));
        // The states run 1, 2, 3, 1, 2, 3, ...: six groups of 6 and then 1 + 2.
        Assert.Equal(39u, word.TotalOfStates());
    }

    [Fact]
    public void RemoveMergesTheStateIntoTheNeighbour()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE(u);
        for (int i = 0; i < 4; ++i)
        {
            word.append_unichar_id(3 + i, 1 + i, 0.0f, -1.0f);
        }
        // States 1, 2, 3, 4: removing two choices after the first adds their blobs to the first.
        word.remove_unichar_ids(1, 2);
        Assert.Equal(2u, word.length());
        Assert.Equal(6u, word.state(0));
        Assert.Equal(4u, word.state(1));
        Assert.Equal(3, word.unichar_id(0));
        Assert.Equal(6, word.unichar_id(1));
        // Removing the first choice adds its blobs to the next one.
        word.remove_unichar_id(0);
        Assert.Equal(1u, word.length());
        Assert.Equal(10u, word.state(0));
        Assert.Throws<TessErrorException>(() => word.remove_unichar_ids(0, 2));
    }

    [Fact]
    public void ConcatenationAddsRatingsTakesWorstCertaintyAndMergesPermuters()
    {
        var u = DawgTests.LoadEngUnicharset();
        var first = new WERD_CHOICE("eo", u);
        first.set_rating(2.0f);
        first.set_certainty(-1.0f);
        first.set_permuter((byte)PermuterType.SYSTEM_DAWG_PERM);
        var second = new WERD_CHOICE("n", u);
        second.set_rating(3.0f);
        second.set_certainty(-4.0f);
        second.set_permuter((byte)PermuterType.NUMBER_PERM);
        second.set_adjust_factor(2.0f);
        second.set_dangerous_ambig_found_(true);
        first.operator_plus_assign(second);
        Assert.Equal(3u, first.length());
        Assert.Equal(5.0f, first.rating());
        Assert.Equal(-4.0f, first.certainty());
        Assert.Equal(2.0f, first.adjust_factor());
        Assert.True(first.dangerous_ambig_found());
        Assert.Equal((byte)PermuterType.COMPOUND_PERM, first.permuter());
        Assert.Equal("eon", Encoding.UTF8.GetString(first.unichar_string()));
        // NO_PERM takes the permuter of the other word.
        var third = new WERD_CHOICE(u);
        third.operator_plus_assign(second);
        Assert.Equal((byte)PermuterType.NUMBER_PERM, third.permuter());
        // Words of different unicharsets cannot be added.
        var other = new WERD_CHOICE(SpaceOnly());
        Assert.Throws<TessErrorException>(() => other.operator_plus_assign(second));
    }

    [Fact]
    public void CopyConstructorAndAssignmentCopyTheWord()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE("eon", u);
        word.set_permuter((byte)PermuterType.TOP_CHOICE_PERM);
        word.set_x_heights(1.0f, 2.0f);
        word.SetAllScriptPositions(ScriptPos.SP_SUPERSCRIPT);
        var copy = new WERD_CHOICE(word);
        Assert.Equal("eon", Encoding.UTF8.GetString(copy.unichar_string()));
        Assert.Equal((byte)PermuterType.TOP_CHOICE_PERM, copy.permuter());
        Assert.Equal(2.0f, copy.max_x_height());
        Assert.Equal(ScriptPos.SP_SUPERSCRIPT, copy.BlobPosition(1));
        Assert.Equal(ScriptPos.SP_NORMAL, copy.BlobPosition(3));
        var target = new WERD_CHOICE(u);
        target.operator_assign(word);
        Assert.Equal(3u, target.length());
        Assert.Equal(word.unichar_ids(), target.unichar_ids());
        // A copy is a separate word.
        copy.remove_last_unichar_id();
        Assert.Equal(3u, word.length());
    }

    [Fact]
    public void PunctuationStrippingAndTerminalPunctuationComparison()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE("-eon-", u);
        Assert.Equal(5u, word.length());
        word.punct_stripped(out uint start, out uint end);
        Assert.Equal(1u, start);
        Assert.Equal(4u, end);
        var plain = new WERD_CHOICE("eon", u);
        Assert.True(Ratngs.EqualIgnoringCaseAndTerminalPunct(word, plain));
        Assert.False(Ratngs.EqualIgnoringCaseAndTerminalPunct(plain, new WERD_CHOICE("eo", u)));
        Assert.False(Ratngs.EqualIgnoringCaseAndTerminalPunct(plain, new WERD_CHOICE("eon", SpaceOnly())));
        var spaces = new WERD_CHOICE("  ", u);
        Assert.True(spaces.IsAllSpaces());
        Assert.False(plain.IsAllSpaces());
    }

    [Fact]
    public void ShallowCopyTakesTheRangeAndClampsAnEmptyOne()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE("-eon-", u);
        WERD_CHOICE middle = word.shallow_copy(1, 4);
        Assert.Equal("eon", Encoding.UTF8.GetString(middle.unichar_string()));
        Assert.Equal(0.0f, middle.rating());
        Assert.True(word.shallow_copy(3, 1).empty());
        Assert.Throws<TessErrorException>(() => word.shallow_copy(0, 6));
    }

    [Fact]
    public void MatrixCoordOfAWordFollowsTheStates()
    {
        var u = DawgTests.LoadEngUnicharset();
        var word = new WERD_CHOICE(u);
        word.append_unichar_id(3, 1, 0.0f, -1.0f);
        word.append_unichar_id(4, 2, 0.0f, -1.0f);
        word.append_unichar_id(5, 3, 0.0f, -1.0f);
        Assert.Equal(new MATRIX_COORD(0, 0).col, word.MatrixCoord(0).col);
        MATRIX_COORD second = word.MatrixCoord(1);
        Assert.Equal(1, second.col);
        Assert.Equal(2, second.row);
        MATRIX_COORD third = word.MatrixCoord(2);
        Assert.Equal(3, third.col);
        Assert.Equal(5, third.row);
        var ratings = new MATRIX(6, 3);
        Assert.Null(ratings.get(1, 2));
        BLOB_CHOICE_LIST created = word.blob_choices(1, ratings);
        Assert.True(created.Empty());
        Assert.Same(created, ratings.get(1, 2));
        Assert.Same(created, word.blob_choices(1, ratings));
        word.UpdateStateForSplit(0);
        Assert.Equal(2u, word.state(0));
        word.UpdateStateForSplit(100);
        Assert.Equal(2u, word.state(0));
        Assert.Equal(7u, word.TotalOfStates());
    }

    [Fact]
    public void ScriptPositionsFollowTheBlobBoxes()
    {
        var u = new UNICHARSET();
        u.unichar_insert("a");
        int a = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT;
        u.set_top_bottom(a, 40, 70, 100, 130);
        var word = new WERD_CHOICE(u);
        for (int i = 0; i < 4; ++i)
        {
            word.append_unichar_id(a, 1, 0.0f, -1.0f);
        }
        var blobs = new FixedBlobs(
            new TBOX(0, 64, 10, 120),    // on the baseline: normal
            new TBOX(10, 100, 20, 150),  // bottom 100 > 70 + 20: superscript
            new TBOX(20, 10, 30, 60),    // top 60 < 100 - 20 and bottom 10 < 44: subscript
            new TBOX(30, -200, 40, -100)); // bottom <= -128: drop cap
        word.SetScriptPositions(false, blobs);
        Assert.Equal(ScriptPos.SP_NORMAL, word.BlobPosition(0));
        Assert.Equal(ScriptPos.SP_SUPERSCRIPT, word.BlobPosition(1));
        Assert.Equal(ScriptPos.SP_SUBSCRIPT, word.BlobPosition(2));
        Assert.Equal(ScriptPos.SP_DROPCAP, word.BlobPosition(3));
        // With small caps only drop caps are kept.
        word.SetScriptPositions(true, blobs);
        Assert.Equal(ScriptPos.SP_NORMAL, word.BlobPosition(1));
        Assert.Equal(ScriptPos.SP_DROPCAP, word.BlobPosition(3));
        // A different number of blobs than the total of the states leaves everything normal.
        word.SetScriptPositions(false, new FixedBlobs(new TBOX(0, 0, 1, 1)));
        Assert.Equal(ScriptPos.SP_NORMAL, word.BlobPosition(3));
        Assert.Equal("DROPC", Ratngs.ScriptPosToString(ScriptPos.SP_DROPCAP));
        Assert.Equal("SP_UNKNOWN", Ratngs.ScriptPosToString((ScriptPos)9));
    }

    private sealed class FixedBlobs : ITwerdBlobBoxes
    {
        private readonly TBOX[] boxes;

        internal FixedBlobs(params TBOX[] boxes)
        {
            this.boxes = boxes;
        }

        public int NumBlobs()
        {
            return boxes.Length;
        }

        public TBOX BlobBoundingBox(int index)
        {
            return boxes[index];
        }
    }

    private static BLOB_CHOICE_LIST ListOf(int col, int row, params int[] ids)
    {
        var list = new BLOB_CHOICE_LIST();
        var it = new BLOB_CHOICE_IT(list);
        foreach (int id in ids)
        {
            var choice = new BLOB_CHOICE(id, 1.0f, -1.0f, 0, 0.0f, 0.0f, 0.0f, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER);
            choice.set_matrix_cell(col, row);
            it.AddToEnd(choice);
        }
        return list;
    }

    [Fact]
    public void MatrixSplitMovesTheCellsAndUpdatesTheChoices()
    {
        var matrix = new MATRIX(4, 2);
        BLOB_CHOICE_LIST diagonal0 = ListOf(0, 0, 5);
        BLOB_CHOICE_LIST wide0 = ListOf(0, 1, 6);
        BLOB_CHOICE_LIST diagonal2 = ListOf(2, 2, 7);
        matrix.put(0, 0, diagonal0);
        matrix.put(0, 1, wide0);
        matrix.put(2, 2, diagonal2);
        Assert.True(matrix.Classified(0, 1));
        Assert.False(matrix.Classified(1, 1));
        // The cell (0,1) is on the last band, so the new matrix gets a wider band.
        MATRIX bigger = matrix.ConsumeAndMakeBigger(1);
        Assert.Equal(5, bigger.dimension());
        Assert.Equal(3, bigger.bandwidth());
        Assert.Same(diagonal0, bigger.get(0, 0));
        Assert.Same(wide0, bigger.get(0, 2));
        Assert.Same(diagonal2, bigger.get(3, 3));
        Assert.Equal(2, wide0.First()!.matrix_cell().row);
        Assert.Equal(3, diagonal2.First()!.matrix_cell().col);
        Assert.Null(bigger.get(1, 1));
        // Without a cell on the last band the width stays.
        var narrow = new MATRIX(3, 2);
        narrow.put(1, 1, ListOf(1, 1, 5));
        Assert.Equal(2, narrow.ConsumeAndMakeBigger(1).bandwidth());
    }

    [Fact]
    public void MatrixDeepCopyAndBandIncrease()
    {
        var matrix = new MATRIX(3, 2);
        BLOB_CHOICE_LIST cell = ListOf(1, 2, 5, 6);
        matrix.put(1, 2, cell);
        MATRIX copy = matrix.DeepCopy();
        BLOB_CHOICE_LIST copied = copy.get(1, 2)!;
        Assert.NotSame(cell, copied);
        Assert.Equal(2, copied.Length());
        Assert.NotSame(cell.First(), copied.First());
        Assert.Equal(5, copied.First()!.unichar_id());
        copied.First()!.set_unichar_id(9);
        Assert.Equal(5, cell.First()!.unichar_id());
        matrix.IncreaseBandSize(3);
        Assert.Equal(3, matrix.bandwidth());
        Assert.Equal(3, matrix.dimension());
        Assert.Same(cell, matrix.get(1, 2));
        Assert.Null(matrix.get(0, 2));
        matrix.put(0, 2, cell);
        Assert.Same(cell, matrix.get(0, 2));
        Assert.Throws<TessErrorException>(() => matrix.get(2, 1));
        Assert.Throws<TessErrorException>(() => matrix.get(0, 3));
    }

    [Fact]
    public void MatrixCoordMappingAndValidity()
    {
        var matrix = new MATRIX(4, 2);
        Assert.True(new MATRIX_COORD(0, 1).Valid(matrix));
        Assert.False(new MATRIX_COORD(0, 2).Valid(matrix));
        Assert.False(new MATRIX_COORD(3, 4).Valid(matrix));
        Assert.False(new MATRIX_COORD(2, 1).Valid(matrix));
        var coord = new MATRIX_COORD(2, 3);
        coord.MapForSplit(1);
        Assert.Equal(3, coord.col);
        Assert.Equal(4, coord.row);
        coord = new MATRIX_COORD(1, 1);
        coord.MapForSplit(1);
        Assert.Equal(1, coord.col);
        Assert.Equal(2, coord.row);
        coord = new MATRIX_COORD(0, 0);
        coord.MapForSplit(1);
        Assert.Equal(0, coord.row);
        var invalid = new MATRIX_COORD(2, 1);
        Assert.Throws<TessErrorException>(() => invalid.MapForSplit(0));
    }

    [Fact]
    public void AttachOnCornerMovesTheCellsOfTheSecondMatrix()
    {
        var first = new MATRIX(2, 2);
        var second = new MATRIX(3, 3);
        BLOB_CHOICE_LIST a = ListOf(0, 1, 5);
        BLOB_CHOICE_LIST b = ListOf(1, 2, 6);
        first.put(0, 1, a);
        second.put(1, 2, b);
        first.AttachOnCorner(second);
        Assert.Equal(5, first.dimension());
        Assert.Equal(3, first.bandwidth());
        Assert.Same(a, first.get(0, 1));
        Assert.Same(b, first.get(3, 4));
        Assert.Null(second.get(1, 2));
    }
}
