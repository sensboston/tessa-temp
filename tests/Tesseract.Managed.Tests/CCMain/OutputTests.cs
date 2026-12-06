// Tests of the functions of ccmain/output.cpp that the port has (determine_newline_type, get_rep_char, count_alphas,
// count_alphanums, acceptable_number_string). Upstream has no unit test for them; the values are worked out by hand from
// the code of upstream, and the native comparison is in FontStyleReferenceTests (NEWLINE, NUMSTR and WORDFN rows).
using System;
using System.IO;
using System.Text;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using TessEngine = Tesseract.CCMain.Tesseract;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;

namespace Tesseract.Tests.CCMain;

public sealed class OutputTests
{
    private static WERD MakeWord(int left, int right, int blanks, bool end_of_line)
    {
        var blobs = new C_BLOB_LIST();
        var it = new C_BLOB_IT(blobs);
        it.AddAfterThenMove(C_BLOB.FakeBlob(new TBOX((short)left, 0, (short)right, 10)));
        var word = new WERD(blobs, (byte)blanks, null);
        word.set_flag(WERD_FLAGS.W_EOL, end_of_line);
        return word;
    }

    // A block of 400 pixels in width with the given space.
    private static BLOCK MakeBlock(short space)
    {
        return new BLOCK("block", true, 0, space, 0, 0, 400, 100);
    }

    [Fact]
    public void NewlineTypeOfAWordInsideTheLine()
    {
        BLOCK block = MakeBlock(5);
        WERD word = MakeWord(10, 50, 1, false);
        WERD next = MakeWord(60, 100, 1, false);
        Assert.Equal('\0', Output.determine_newline_type(word, block, next, block));
    }

    [Fact]
    public void NewlineTypeAtTheEndOfTheBlock()
    {
        BLOCK block = MakeBlock(5);
        BLOCK other = MakeBlock(5);
        WERD word = MakeWord(10, 50, 1, true);
        WERD next = MakeWord(60, 100, 1, false);
        Assert.Equal(Output.CTRL_NEWLINE, Output.determine_newline_type(word, block, null, block));
        Assert.Equal(Output.CTRL_NEWLINE, Output.determine_newline_type(word, block, next, null));
        Assert.Equal(Output.CTRL_NEWLINE, Output.determine_newline_type(word, block, next, other));
    }

    // A next word with a space before it is tabbed: a hard line break.
    [Fact]
    public void NewlineTypeOfATabbedWordIsHard()
    {
        BLOCK block = MakeBlock(5);
        WERD word = MakeWord(10, 50, 1, true);
        WERD next = MakeWord(60, 100, 1, false);
        Assert.Equal(Output.CTRL_HARDLINE, Output.determine_newline_type(word, block, next, block));
    }

    // The gap to the end of the line (block right 400 - word right 50 - space 5 = 345) against the width of the next word.
    [Fact]
    public void NewlineTypeComparesTheGapWithTheNextWord()
    {
        BLOCK block = MakeBlock(5);
        WERD word = MakeWord(10, 50, 1, true);
        WERD wide = MakeWord(0, 346, 0, false);
        WERD exact = MakeWord(0, 345, 0, false);
        // 345 > 346 is false: the next word would have fitted on the line, so the line was ended by the author.
        Assert.Equal(Output.CTRL_NEWLINE, Output.determine_newline_type(word, block, wide, block));
        Assert.Equal(Output.CTRL_NEWLINE, Output.determine_newline_type(word, block, exact, block));
        WERD narrow = MakeWord(0, 344, 0, false);
        Assert.Equal(Output.CTRL_HARDLINE, Output.determine_newline_type(word, block, narrow, block));
    }

    private static TessEngine MakeEngine()
    {
        var tess = new TessEngine(new LstmParams());
        string path = Path.Combine(AppContext.BaseDirectory, "eng.unicharset");
        Assert.True(tess.unicharset.load_from_file(path));
        return tess;
    }

    private static bool Number(TessEngine tess, string text)
    {
        byte[] s = Encoding.UTF8.GetBytes(text);
        var lengths = new byte[s.Length];
        Array.Fill(lengths, (byte)1);
        return tess.acceptable_number_string(s, lengths);
    }

    [Fact]
    public void AcceptsNumbers()
    {
        TessEngine tess = MakeEngine();
        foreach (string text in new[] { "", "1", "12", "$1,234.56", "-5", "+5", ".5", "(12)", "12%", "(12%)", "1-2-3",
                                        "12,5" })
        {
            Assert.True(Number(tess, text), text);
        }
    }

    [Fact]
    public void RejectsWhatIsNoNumber()
    {
        TessEngine tess = MakeEngine();
        foreach (string text in new[] { "a", "1a", "a1", "%", "%1", "1%2", "12)3", "(12)%", "$$1", "1..2", "1%%" })
        {
            Assert.False(Number(tess, text), text);
        }
    }

    // The character of the word is a digit of the unicharset, so a character of several bytes that is no digit ends it.
    [Fact]
    public void MultiByteCharacterIsNoDigit()
    {
        TessEngine tess = MakeEngine();
        byte[] s = { 0xe2, 0x82, 0xac, (byte)'5' };
        Assert.False(tess.acceptable_number_string(s, new byte[] { 3, 1 }));
    }

    private static WERD_CHOICE MakeChoice(TessEngine tess, string text)
    {
        var choice = new WERD_CHOICE(tess.unicharset);
        foreach (char c in text)
        {
            int id = tess.unicharset.unichar_to_id(c.ToString());
            Assert.True(id >= 0, "no id for " + c);
            choice.append_unichar_id(id, 1, 1.0f, -1.0f);
        }
        return choice;
    }

    [Fact]
    public void CountsAlphasAndAlphanums()
    {
        TessEngine tess = MakeEngine();
        WERD_CHOICE choice = MakeChoice(tess, "ab1-2c");
        Assert.Equal(3, tess.count_alphas(choice));
        Assert.Equal(5, tess.count_alphanums(choice));
        Assert.Equal(0, tess.count_alphas(MakeChoice(tess, "12-")));
        Assert.Equal(2, tess.count_alphanums(MakeChoice(tess, "12-")));
        Assert.Equal(0, tess.count_alphanums(MakeChoice(tess, "")));
    }

    // The repeated character is the first one that was not rejected; without one it is unrecognised_char.
    [Fact]
    public void RepeatedCharacterIsTheFirstAcceptedOne()
    {
        TessEngine tess = MakeEngine();
        var word = new WERD_RES();
        word.uch_set = tess.unicharset;
        word.best_choice = MakeChoice(tess, "abc");
        word.reject_map.initialise(3);
        Assert.Equal(tess.unicharset.unichar_to_id("a"), tess.get_rep_char(word));
        word.reject_map[0].setrej_tess_failure();
        Assert.Equal(tess.unicharset.unichar_to_id("b"), tess.get_rep_char(word));
        word.reject_map[1].setrej_tess_failure();
        word.reject_map[2].setrej_tess_failure();
        Assert.Equal(tess.unicharset.unichar_to_id("|"), tess.get_rep_char(word));
        word.best_choice = null;
        word.reject_map.initialise(3);
        Assert.Equal(tess.unicharset.unichar_to_id("|"), tess.get_rep_char(word));
    }
}
