// Tests of the estimation of bold, italic and underlined (ccmain/fontstyle.cpp) that need no model.
//
// Ported from upstream unittest/fontstyle_test.cc (tag 5.5.5), the parts that do not use TessBaseAPI:
// FontStyleTest.MeasuresSlant, DiagonalStrokesHaveNoSlant, MeasuresStrokeWidth, StrokeWidthBetweenPixels,
// IgnoresSpecks, MeasuresSingleRow, RejectsUnusableImages, SameStrokesShareTextSize, OtherStrokesKeepTextSize,
// CorrectsXHeight, SameHeightsShareTextSize, ItalicWordsHaveOwnReference, NamelessFonts and the whole fixture
// UnderlineTest. The tests that recognize phototest.tif are in FontStyleApiTests. EXPECT_FLOAT_EQ (4 ULP) is
// AssertFloatEq; EXPECT_NEAR is Assert.InRange.
using System;
using System.Collections.Generic;
using System.Linq;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Image = Tesseract.CCStruct.Image;

namespace Tesseract.Tests.CCMain;

public sealed class FontStyleTests
{
    // gtest: EXPECT_FLOAT_EQ, equal within 4 units in the last place.
    internal static void AssertFloatEq(float expected, float actual, string message = "")
    {
        int a = BitConverter.SingleToInt32Bits(expected);
        int b = BitConverter.SingleToInt32Bits(actual);
        if (a < 0)
        {
            a = int.MinValue - a;
        }
        if (b < 0)
        {
            b = int.MinValue - b;
        }
        Assert.True(Math.Abs((long)a - b) <= 4, "expected " + expected.ToString("R") + ", got " + actual.ToString("R") + " " + message);
    }

    // Returns a binary image with four vertical bars of the given width. A positive slant shifts the upper end of the
    // bars to the right.
    private static Image MakeBars(int stroke_width, float slant)
    {
        const int kWidth = 200;
        const int kHeight = 60;
        Pix pix = Pix.Create(kWidth, kHeight, 1);
        for (int y = 0; y < kHeight; ++y)
        {
            int shift = (int)MathF.Round(slant * (kHeight - 1 - y), MidpointRounding.AwayFromZero);
            for (int left = 40; left < 140; left += 25)
            {
                for (int x = 0; x < stroke_width; ++x)
                {
                    pix.SetPixel(left + shift + x, y, 1);
                }
            }
        }
        return new Image(pix);
    }

    [Fact]
    public void MeasuresSlant()
    {
        foreach (float slant in new[] { -0.1f, -0.03f, 0.0f, 0.03f, 0.1f, 0.2f, 0.3f, 0.35f })
        {
            Image pix = MakeBars(4, slant);
            var shape = new TextShape();
            Assert.True(FontStyle.MeasureTextShape(pix, shape));
            Assert.True(shape.has_slant, "slant " + slant);
            Assert.InRange(shape.slant, slant - 0.015f, slant + 0.015f);
        }
    }

    // Strokes which are steeper than those of italic text are diagonal strokes and give no slant.
    [Fact]
    public void DiagonalStrokesHaveNoSlant()
    {
        foreach (float slant in new[] { -0.3f, 0.5f })
        {
            Image pix = MakeBars(4, slant);
            var shape = new TextShape();
            Assert.True(FontStyle.MeasureTextShape(pix, shape));
            Assert.False(shape.has_slant, "slant " + slant);
            Assert.Equal(0.0f, shape.slant);
            AssertFloatEq(4.0f, shape.stroke_width, "slant " + slant);
        }
    }

    // The stroke width is measured along the pixel rows, so it does not depend on the slant.
    [Fact]
    public void MeasuresStrokeWidth()
    {
        foreach (int stroke_width in new[] { 1, 2, 3, 5, 8 })
        {
            foreach (float slant in new[] { 0.0f, 0.25f })
            {
                Image pix = MakeBars(stroke_width, slant);
                var shape = new TextShape();
                Assert.True(FontStyle.MeasureTextShape(pix, shape));
                AssertFloatEq(stroke_width, shape.stroke_width, "stroke width " + stroke_width + ", slant " + slant);
            }
        }
    }

    // Strokes of two widths give a median between the widths, which moves with the share of each width.
    [Fact]
    public void StrokeWidthBetweenPixels()
    {
        const int kHeight = 40;
        float last_width = 0.0f;
        foreach (int wide_rows in new[] { 8, 16, 24, 32 })
        {
            Pix pix = Pix.Create(40, kHeight, 1);
            for (int y = 0; y < kHeight; ++y)
            {
                int stroke_width = y < wide_rows ? 4 : 3;
                for (int x = 0; x < stroke_width; ++x)
                {
                    pix.SetPixel(10 + x, y, 1);
                }
            }
            var shape = new TextShape();
            Assert.True(FontStyle.MeasureTextShape(new Image(pix), shape));
            Assert.True(shape.stroke_width > 2.5f);
            Assert.True(shape.stroke_width < 4.5f);
            Assert.True(shape.stroke_width > last_width, wide_rows + " wide rows");
            last_width = shape.stroke_width;
        }
    }

    // Specks of noise are no strokes, even if there are more of them than rows of the strokes.
    [Fact]
    public void IgnoresSpecks()
    {
        foreach (float slant in new[] { 0.0f, 0.2f })
        {
            Image image = MakeBars(5, slant);
            Pix pix = image.Pix!;
            int width = pix.Width;
            int height = pix.Height;
            int num_specks = 0;
            for (int y = 0; y < height; y += 2)
            {
                // Single pixels left and right of the bars, which touch no other text.
                for (int x = y % 4; x < width; x += 4)
                {
                    if (x < 35 || x >= 160)
                    {
                        pix.SetPixel(x, y, 1);
                        ++num_specks;
                    }
                }
            }
            // The bars have four runs of pixels in each row.
            Assert.True(num_specks > 4 * height);
            var shape = new TextShape();
            Assert.True(FontStyle.MeasureTextShape(image, shape));
            AssertFloatEq(5.0f, shape.stroke_width, "slant " + slant);
            Assert.True(shape.has_slant, "slant " + slant);
            Assert.InRange(shape.slant, slant - 0.015f, slant + 0.015f);
        }
    }

    // Text which is not higher than a pixel still has a stroke width.
    [Fact]
    public void MeasuresSingleRow()
    {
        Pix pix = Pix.Create(50, 1, 1);
        for (int x = 10; x < 16; ++x)
        {
            pix.SetPixel(x, 0, 1);
        }
        var shape = new TextShape();
        Assert.True(FontStyle.MeasureTextShape(new Image(pix), shape));
        AssertFloatEq(6.0f, shape.stroke_width);
    }

    [Fact]
    public void RejectsUnusableImages()
    {
        var shape = new TextShape();
        shape.slant = 7.0f;
        Assert.False(FontStyle.MeasureTextShape(null, shape));
        Assert.False(FontStyle.MeasureTextShape(new Image(Pix.Create(50, 20, 1)), shape));
        Assert.False(FontStyle.MeasureTextShape(new Image(Pix.Create(50, 20, 8)), shape));
        // A failed measurement does not change the shape.
        Assert.Equal(7.0f, shape.slant);
    }

    // Adds words of one text line with the given x-height of the line, stroke width and height above the baseline. The
    // words have lowercase letters.
    private static void AddWords(int num_words, int row, float x_height, float stroke, float height,
                                 List<WordStrokes> words)
    {
        for (int i = 0; i < num_words; ++i)
        {
            var word = new WordStrokes();
            word.row = row;
            word.x_height = x_height;
            word.stroke = stroke;
            word.height = height;
            word.has_lower = true;
            word.reliable = true;
            words.Add(word);
        }
    }

    // Text lines with the same strokes have the same font and size, so small differences of their x-heights must not
    // change the weight of their words.
    [Fact]
    public void SameStrokesShareTextSize()
    {
        var words = new List<WordStrokes>();
        float[] x_heights = { 12.0f, 13.0f, 12.0f, 13.0f, 12.0f };
        for (int row = 0; row < 5; ++row)
        {
            // The words have ascenders, so they do not contradict the x-height.
            AddWords(8, row, x_heights[row], 3.0f, 17.0f, words);
        }
        // Bold words in a line do not change the stroke width of the line.
        words[9].stroke = words[10].stroke = words[11].stroke = 4.5f;
        FontStyle.SetWordWeights(words);
        for (int i = 0; i < words.Count; ++i)
        {
            AssertFloatEq((i >= 9 && i <= 11 ? 4.5f : 3.0f) / 12.0f, words[i].weight, "word " + i);
        }
    }

    // A line which is bold throughout has other strokes than the rest of the page, and a line with larger text has
    // higher words, even if its strokes are those of the bold line. Both keep their own x-height.
    [Fact]
    public void OtherStrokesKeepTextSize()
    {
        var words = new List<WordStrokes>();
        for (int row = 0; row < 4; ++row)
        {
            AddWords(8, row, 20.0f, 4.0f, 28.0f, words);
        }
        AddWords(5, 4, 20.0f, 6.0f, 28.0f, words);
        AddWords(5, 5, 28.0f, 5.6f, 39.0f, words);
        FontStyle.SetWordWeights(words);
        for (int i = 0; i < words.Count; ++i)
        {
            AssertFloatEq(words[i].row == 4 ? 0.3f : 0.2f, words[i].weight, "word " + i);
        }
    }

    // The x-height of a line is wrong if words with lowercase letters are much lower, or if words of capital letters
    // are not higher.
    [Fact]
    public void CorrectsXHeight()
    {
        var words = new List<WordStrokes>();
        for (int row = 0; row < 4; ++row)
        {
            AddWords(8, row, 20.0f, 4.0f, 28.0f, words);
        }
        // A bold line with the height of the capital letters as x-height: one word without ascenders shows the real
        // x-height.
        AddWords(5, 4, 28.0f, 6.0f, 28.0f, words);
        words[words.Count - 1].height = 20.0f;
        // The same for a line of capital letters.
        AddWords(5, 5, 28.0f, 8.0f, 28.0f, words);
        for (int i = words.Count - 5; i < words.Count; ++i)
        {
            words[i].has_lower = false;
            words[i].capitals_only = true;
        }
        // A line of a script without lowercase letters keeps its x-height.
        AddWords(5, 6, 28.0f, 10.0f, 28.0f, words);
        for (int i = words.Count - 5; i < words.Count; ++i)
        {
            words[i].has_lower = false;
        }
        FontStyle.SetWordWeights(words);
        float[] expected = { 0.2f, 0.2f, 0.2f, 0.2f, 6.0f / 20.0f, 8.0f / (0.7f * 28.0f), 10.0f / 28.0f };
        for (int i = 0; i < words.Count; ++i)
        {
            AssertFloatEq(expected[words[i].row], words[i].weight, "word " + i);
        }
    }

    // A wrong x-height which the words of the line do not show is outvoted by the lines with the same strokes and the
    // same height of the words.
    [Fact]
    public void SameHeightsShareTextSize()
    {
        var words = new List<WordStrokes>();
        float[] x_heights = { 20.0f, 28.0f, 20.0f, 20.0f, 28.0f };
        for (int row = 0; row < 5; ++row)
        {
            AddWords(8, row, x_heights[row], 4.0f, 28.0f, words);
        }
        foreach (WordStrokes word in words)
        {
            // Capital letters with accents say nothing about the x-height.
            word.has_lower = false;
        }
        FontStyle.SetWordWeights(words);
        for (int i = 0; i < words.Count; ++i)
        {
            AssertFloatEq(0.2f, words[i].weight, "word " + i);
        }
    }

    // The italic of some fonts is lighter than the upright font. Italic words are compared with the other italic words
    // then.
    [Fact]
    public void ItalicWordsHaveOwnReference()
    {
        foreach (int num_italic in new[] { 3, 6 })
        {
            var words = new List<WordStrokes>();
            for (int row = 0; row < 3; ++row)
            {
                AddWords(10, row, 20.0f, 4.0f, 28.0f, words);
            }
            for (int i = 0; i < num_italic; ++i)
            {
                words[3 * i].italic = true;
                words[3 * i].stroke = 3.0f;
            }
            // A bold italic word.
            words[25].italic = true;
            words[25].stroke = 4.6f;
            FontStyle.SetWordWeights(words);
            // Seven italic words are enough for a reference, four are not.
            float scale = num_italic == 6 ? 0.75f : 1.0f;
            for (int i = 0; i < words.Count; ++i)
            {
                float stroke = words[i].italic ? words[i].stroke / scale : words[i].stroke;
                AssertFloatEq(stroke / 20.0f, words[i].weight, "word " + i);
            }
        }
    }

    [Fact]
    public void NamelessFonts()
    {
        foreach (bool bold in new[] { false, true })
        {
            foreach (bool italic in new[] { false, true })
            {
                FontInfo font = FontStyle.NamelessFont(bold, italic);
                Assert.NotNull(font);
                Assert.Null(font.name);
                Assert.Equal(-1, font.universal_id);
                Assert.Equal(bold, font.is_bold());
                Assert.Equal(italic, font.is_italic());
                Assert.False(font.is_fixed_pitch());
                Assert.False(font.is_serif());
                Assert.False(font.is_fraktur());
                // The same style always gives the same font.
                Assert.Same(font, FontStyle.NamelessFont(bold, italic));
            }
        }
        // Fonts without a name can be compared, and differ from each other and from fonts with a name.
        FontInfo regular = FontStyle.NamelessFont(false, false);
        FontInfo boldFont = FontStyle.NamelessFont(true, false);
        FontInfo regularAgain = regular;
        Assert.True(regular == regularAgain);
        Assert.False(regular == boldFont);
        var named = new FontInfo();
        named.name = "Arial";
        Assert.False(regular == named);
        Assert.False(named == regular);
        FontInfo namedAgain = named;
        Assert.True(named == namedAgain);
    }

    // A text line for the search of underlines: an image with words of vertical bars, which stand for the stems of
    // letters with the x-height kXHeight. The baseline rises by the given number of rows from the left to the right.
    // (UnderlineTest of upstream; xUnit makes one instance for every test, so the constructor is SetUp.)
    public sealed class UnderlineTests
    {
        private const int kWidth = 600;
        private const int kHeight = 90;
        private const int kXHeight = 20;

        // Row below the stems at the left edge of the image.
        private const int kBaseline = 50;

        private readonly Pix pix_;
        private List<float> baseline_ = new List<float>();
        private readonly List<(int first, int second)> words_ = new List<(int first, int second)>();

        public UnderlineTests()
        {
            pix_ = Pix.Create(kWidth, kHeight, 1);
        }

        // Sets the baseline. Call this before the words are added.
        private void SetRise(int rise)
        {
            baseline_ = new List<float>(new float[kWidth]);
            for (int x = 0; x < kWidth; ++x)
            {
                baseline_[x] = kBaseline - (float)rise * x / (kWidth - 1);
            }
        }

        // Returns the first row below the baseline in the given column.
        private int Row(int x)
        {
            return (int)MathF.Floor(baseline_[x] + 0.5f);
        }

        // Adds a word from the column left to the column right.
        private void AddWord(int left, int right)
        {
            if (baseline_.Count == 0)
            {
                SetRise(0);
            }
            for (int stem = left; stem + 3 <= right + 1; stem += 9)
            {
                for (int x = stem; x < stem + 3; ++x)
                {
                    for (int y = Row(x) - kXHeight; y < Row(x); ++y)
                    {
                        pix_.SetPixel(x, y, 1);
                    }
                }
            }
            words_.Add((left, right));
        }

        // Draws a line from the column left to the column right which is parallel to the baseline. offset is the
        // distance of its upper edge from the first row below the baseline.
        private void AddLine(int left, int right, int offset, int thickness)
        {
            for (int x = left; x <= right; ++x)
            {
                for (int y = Row(x) + offset; y < Row(x) + offset + thickness; ++y)
                {
                    pix_.SetPixel(x, y, 1);
                }
            }
        }

        private List<bool> Find()
        {
            return FontStyle.FindUnderlinedWords(new Image(pix_), baseline_, kXHeight, words_);
        }

        private static void AssertFlags(List<bool> actual, params bool[] expected)
        {
            Assert.Equal(expected, actual.ToArray());
        }

        [Fact]
        public void FindsUnderlinedWord()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddWord(280, 380);
            AssertFlags(Find(), false, false, false);
            AddLine(160, 260, 4, 2);
            AssertFlags(Find(), false, true, false);
        }

        // A line below several words underlines all of them, also the short ones.
        [Fact]
        public void FindsUnderlinedRun()
        {
            AddWord(60, 140);
            AddWord(160, 172);
            AddWord(190, 290);
            AddWord(310, 400);
            AddLine(160, 290, 5, 3);
            AssertFlags(Find(), false, true, true, false);
        }

        // The line of a short word alone could be a part of a letter.
        [Fact]
        public void IgnoresShortLines()
        {
            AddWord(60, 140);
            AddWord(160, 172);
            AddWord(190, 290);
            AddLine(160, 172, 4, 2);
            AssertFlags(Find(), false, false, false);
        }

        // The baseline of the layout analysis is too low where descenders join the text and its underline, so the line
        // can be on it.
        [Fact]
        public void FindsLineOnBaseline()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddLine(160, 260, -3, 3);
            AssertFlags(Find(), false, true);
        }

        [Fact]
        public void FindsLineOfSkewedText()
        {
            SetRise(24);
            AddWord(60, 140);
            AddWord(160, 300);
            AddWord(320, 420);
            AddLine(160, 300, 4, 2);
            AssertFlags(Find(), false, true, false);
        }

        // A line which goes on beyond the text is a ruling, for example of a table.
        [Fact]
        public void RulingIsNoUnderline()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddWord(280, 380);
            AddLine(60, 380, 6, 2);
            AssertFlags(Find(), true, true, true);
            AddLine(381, 420, 6, 2);
            AssertFlags(Find(), false, false, false);
        }

        // The same if the layout analysis added the end of the ruling to a word.
        [Fact]
        public void RulingInWordIsNoUnderline()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddLine(20, 300, 6, 2);
            words_[0] = (20, words_[0].second);
            words_[1] = (words_[1].first, 300);
            AssertFlags(Find(), false, false);
        }

        // A full stop has no pixels at the height of the letters, but it is text, so the line below it does not go on
        // beyond the text.
        [Fact]
        public void LowPunctuationIsText()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddLine(272, 275, -4, 4);
            words_[1] = (words_[1].first, 275);
            AddLine(160, 275, 4, 2);
            AssertFlags(Find(), false, true);
        }

        // The feet of the letters are short lines on the baseline.
        [Fact]
        public void SerifsAreNoUnderline()
        {
            AddWord(60, 240);
            for (int stem = 60; stem + 3 <= 241; stem += 9)
            {
                AddLine(stem - 2, stem + 4, -2, 2);
            }
            AssertFlags(Find(), false);
        }

        // Neither is the bar of a wide letter, which is shorter than a line.
        [Fact]
        public void LetterBarIsNoUnderline()
        {
            AddWord(60, 84);
            AddLine(60, 84, -3, 3);
            AssertFlags(Find(), false);
        }

        // Text on a dark background has no line below it.
        [Fact]
        public void DarkBackgroundIsNoUnderline()
        {
            AddWord(60, 140);
            AddWord(160, 260);
            AddLine(60, 260, 2, 30);
            AssertFlags(Find(), false, false);
        }

        [Fact]
        public void RejectsUnusableInput()
        {
            AddWord(60, 140);
            AddLine(60, 140, 4, 2);
            AssertFlags(Find(), true);
            AssertFlags(FontStyle.FindUnderlinedWords(null, baseline_, kXHeight, words_), false);
            AssertFlags(FontStyle.FindUnderlinedWords(new Image(pix_), baseline_, 0.0f, words_), false);
            baseline_.RemoveAt(baseline_.Count - 1);
            AssertFlags(Find(), false);
            var grey = new Image(Pix.Create(kWidth, kHeight, 8));
            baseline_.Add(kBaseline);
            AssertFlags(FontStyle.FindUnderlinedWords(grey, baseline_, kXHeight, words_), false);
            words_.Clear();
            Assert.Empty(Find());
        }
    }
}
