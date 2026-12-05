// Port of Tesseract 5.5.5 unittest/pageres_test.cc (PAGE_RES, PAGE_RES_IT and WERD_RES).
//
// Not ported: PageIteratorTest.RestartParagraphInLaterBlock,
// PageIteratorTest.NextAfterRestartParagraphVisitsEmptyBlock and
// PageIteratorTest.NextAfterRestartRowVisitsEmptyBlock. They test PageIterator
// (ccmain/pageiterator.cpp), which is not ported yet; the PAGE_RES_IT functions they rely on
// (forward_paragraph, restart_row, start_block with empties) are covered by the first four tests and
// by PageResDifferentialTests.

using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;
using WERD_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>;
using WERD_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_RES>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class PageResTests
{
    // Makes a word of rectangular blobs, one per box.
    private static WERD MakeWord(params TBOX[] boxes)
    {
        C_BLOB_LIST blobs = new C_BLOB_LIST();
        C_BLOB_IT b_it = new C_BLOB_IT(blobs);
        foreach (TBOX box in boxes)
        {
            b_it.AddAfterThenMove(C_BLOB.FakeBlob(box));
        }
        return new WERD(blobs, 1, null);
    }

    // Adds a block with one row per element of rows. Without rows it is empty.
    private static BLOCK AddBlock(BLOCK_LIST blocks, params WERD[][] rows)
    {
        BLOCK block = new BLOCK("", true, 0, 0, 0, 0, 200, 50);
        ROW_IT row_it = new ROW_IT(block.row_list());
        foreach (WERD[] words in rows)
        {
            int[] xstarts = { 0, 200 };
            double[] coeffs = { 0.0, 0.0, 10.0 };
            ROW row = new ROW(1, xstarts, coeffs, 20.0f, 10.0f, -5.0f, 0, 10);
            WERD_IT w_it = new WERD_IT(row.word_list());
            foreach (WERD word in words)
            {
                w_it.AddToEnd(word);
            }
            row.recalc_bounding_box();
            row_it.AddToEnd(row);
        }
        BLOCK_IT block_it = new BLOCK_IT(blocks);
        block_it.AddToEnd(block);
        return block;
    }

    // Adds a block to blocks, with one row holding the given words.
    private static void AddRow(BLOCK_LIST blocks, params WERD[] words)
    {
        AddBlock(blocks, words);
    }

    // Makes a word as the LSTM recognizer gives it: a combination that owns a word with one fake blob
    // per character.
    private static WERD_RES MakeLSTMWord(TBOX[] boxes, UNICHARSET unicharset)
    {
        WERD_RES word_res = new WERD_RES(MakeWord(boxes));
        word_res.combination = true;
        word_res.SetupFake(unicharset);
        return word_res;
    }

    // Makes the word a language gives back when its LSTM recognizer finds no words: its copy of the input
    // word (WordData::lang_words), with the fake result of WERD_RES::SetupFake.
    private static WERD_RES MakeWholeWord(WERD_RES input, UNICHARSET unicharset)
    {
        WERD_RES word_res = new WERD_RES();
        word_res.InitForRetryRecognition(input);
        word_res.SetupFake(unicharset);
        return word_res;
    }

    // Checks that each word of the row has one owner: a combination owns its word, any other word is on
    // the row's word list once, and no two words of the row share a WERD.
    private static void ExpectEachWordOwnedOnce(ROW_RES row_res)
    {
        WERD_LIST row_words = row_res.row!.word_list();
        HashSet<WERD> seen = new HashSet<WERD>(ReferenceEqualityComparer.Instance as IEqualityComparer<WERD>);
        int non_combinations = 0;
        WERD_RES_IT wr_it = new WERD_RES_IT(row_res.word_res_list);
        for (wr_it.MarkCyclePt(); !wr_it.CycledList(); wr_it.Forward())
        {
            WERD_RES word_res = wr_it.Data();
            Assert.True(seen.Add(word_res.word!));
            int on_row = 0;
            WERD_IT w_it = new WERD_IT(row_words);
            for (w_it.MarkCyclePt(); !w_it.CycledList(); w_it.Forward())
            {
                if (ReferenceEquals(w_it.Data(), word_res.word))
                {
                    ++on_row;
                }
            }
            if (word_res.combination)
            {
                Assert.Equal(0, on_row);
            }
            else
            {
                Assert.Equal(1, on_row);
                ++non_combinations;
            }
        }
        Assert.Equal(non_combinations, row_words.Length());
    }

    private static readonly TBOX[] kInputBlobs =
    {
        new TBOX(10, 10, 20, 30), new TBOX(25, 10, 35, 30), new TBOX(40, 10, 50, 30),
    };

    // With several languages, classify_word_and_language can replace a word with LSTM words of one language
    // mixed with the whole input word of another, which shares the input WERD. ReplaceCurrentWord must not
    // link that WERD into the row a second time and then delete it.
    [Fact]
    public void ReplaceCurrentWordCopiesSharedInputWord()
    {
        UNICHARSET unicharset = new UNICHARSET();
        BLOCK_LIST blocks = new BLOCK_LIST();
        WERD input_werd = MakeWord(kInputBlobs);
        input_werd.set_flag(WERD_FLAGS.W_BOL, true);
        input_werd.set_flag(WERD_FLAGS.W_EOL, true);
        AddRow(blocks, input_werd);
        PAGE_RES page_res = new PAGE_RES(false, blocks, null);
        PAGE_RES_IT it = new PAGE_RES_IT(page_res);
        Assert.Same(input_werd, it.word()!.word);

        WERD_RES whole = MakeWholeWord(it.word()!, unicharset);
        WERD_RES lstm = MakeLSTMWord(new[] { new TBOX(60, 10, 70, 30) }, unicharset);
        PointerVector<WERD_RES> words = new PointerVector<WERD_RES>();
        words.push_back(whole);
        words.push_back(lstm);
        it.ReplaceCurrentWord(words);

        // The input WERD is deleted, so no replacement may still use it. Only the pointer values are
        // compared, so this fails cleanly without the fix.
        Assert.NotSame(input_werd, whole.word);
        ExpectEachWordOwnedOnce(it.row()!);
        Assert.False(whole.combination);
        Assert.False(lstm.combination);
        // The whole word gets the input blobs back, one per character.
        Assert.Equal(3, whole.word!.cblob_list().Length());
        Assert.Equal(3u, whole.box_word!.length());
        Assert.Equal(new TBOX(10, 10, 50, 30), whole.word.bounding_box());
        Assert.True(whole.word.flag(WERD_FLAGS.W_BOL));
        Assert.False(whole.word.flag(WERD_FLAGS.W_EOL));
        Assert.False(lstm.word!.flag(WERD_FLAGS.W_BOL));
        Assert.True(lstm.word.flag(WERD_FLAGS.W_EOL));

        it.restart_page();
        Assert.Same(whole, it.word());
        Assert.Same(lstm, it.forward());
        Assert.Null(it.forward());
    }

    // The same, with an input word that is a combination of fuzzy-spaced words (made by ROW_RES), which
    // owns its WERD and deletes it with itself.
    [Fact]
    public void ReplaceCurrentWordCopiesSharedCombinationWord()
    {
        UNICHARSET unicharset = new UNICHARSET();
        BLOCK_LIST blocks = new BLOCK_LIST();
        WERD first = MakeWord(kInputBlobs[0], kInputBlobs[1]);
        WERD second = MakeWord(kInputBlobs[2]);
        second.set_flag(WERD_FLAGS.W_FUZZY_NON, true);
        AddRow(blocks, first, second);
        PAGE_RES page_res = new PAGE_RES(false, blocks, null);
        PAGE_RES_IT it = new PAGE_RES_IT(page_res);
        Assert.True(it.word()!.combination);
        WERD input_werd = it.word()!.word!;

        WERD_RES whole = MakeWholeWord(it.word()!, unicharset);
        WERD_RES lstm = MakeLSTMWord(new[] { new TBOX(60, 10, 70, 30) }, unicharset);
        PointerVector<WERD_RES> words = new PointerVector<WERD_RES>();
        words.push_back(whole);
        words.push_back(lstm);
        it.ReplaceCurrentWord(words);

        // The input WERD is deleted, so no replacement may still use it.
        Assert.NotSame(input_werd, whole.word);
        ExpectEachWordOwnedOnce(it.row()!);
        Assert.True(whole.combination);
        Assert.True(lstm.combination);
        Assert.Equal(3, whole.word!.cblob_list().Length());
        Assert.Equal(new TBOX(10, 10, 50, 30), whole.word.bounding_box());
        // The words of the fuzzy-spaced combination stay on the row.
        Assert.Equal(2, it.row()!.row!.word_list().Length());

        it.restart_page();
        Assert.Same(whole, it.word());
        Assert.Same(lstm, it.forward());
        Assert.Null(it.forward());
    }

    // restart_row() starts from the current block, so use a block after the first.
    [Fact]
    public void RestartRowInLaterBlock()
    {
        BLOCK_LIST blocks = new BLOCK_LIST();
        WERD a1 = MakeWord(kInputBlobs[0]);
        WERD b1 = MakeWord(kInputBlobs[0]);
        WERD b2 = MakeWord(kInputBlobs[1]);
        WERD b3 = MakeWord(kInputBlobs[0]);
        WERD b4 = MakeWord(kInputBlobs[1]);
        WERD c1 = MakeWord(kInputBlobs[0]);
        AddBlock(blocks, new[] { a1 });
        AddBlock(blocks, new[] { b1, b2 }, new[] { b3, b4 });
        AddBlock(blocks, new[] { c1 });
        PAGE_RES page_res = new PAGE_RES(false, blocks, null);
        PAGE_RES_IT it = new PAGE_RES_IT(page_res);
        while (!ReferenceEquals(it.word()!.word, b2))
        {
            it.forward();
        }
        Assert.Same(b1, it.restart_row()!.word);
        Assert.Same(b2, it.forward()!.word);
        Assert.Same(b3, it.forward()!.word);
        Assert.Same(b4, it.forward()!.word);
        ROW_RES row = it.row()!;
        Assert.Same(b3, it.restart_row()!.word);
        Assert.Same(row, it.row());
        Assert.Same(b4, it.forward()!.word);
        Assert.Same(c1, it.forward()!.word);
        Assert.Null(it.forward());
    }

    [Fact]
    public void StartBlockWithEmptyBlock()
    {
        BLOCK_LIST blocks = new BLOCK_LIST();
        WERD a1 = MakeWord(kInputBlobs[0]);
        WERD b1 = MakeWord(kInputBlobs[0]);
        WERD b2 = MakeWord(kInputBlobs[1]);
        AddBlock(blocks, new[] { a1 });
        AddBlock(blocks);
        AddBlock(blocks, new[] { b1 }, new[] { b2 });
        PAGE_RES page_res = new PAGE_RES(false, blocks, null);
        PAGE_RES_IT it = new PAGE_RES_IT(page_res);
        it.restart_page_with_empties();
        Assert.Same(a1, it.word()!.word);

        Assert.Null(it.forward_with_empties());
        BLOCK_RES? empty_block = it.block();
        Assert.NotNull(empty_block);
        Assert.Null(it.start_block(true));
        Assert.Same(empty_block, it.block());

        Assert.Same(b1, it.forward_with_empties()!.word);
        Assert.Same(b2, it.forward_with_empties()!.word);
        BLOCK_RES? block = it.block();
        Assert.Same(b1, it.start_block(true)!.word);
        Assert.Same(block, it.block());
        // As at the start of the page, there is no previous word.
        Assert.Null(it.prev_block());
        Assert.Null(it.prev_word());
        Assert.Same(b2, it.forward_with_empties()!.word);
        Assert.Null(it.forward_with_empties());
        Assert.Null(it.block());
    }
}
