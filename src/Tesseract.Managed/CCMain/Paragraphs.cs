// Port of Tesseract 5.5.5 src/ccmain/paragraphs.cpp: the ASCII list-marker recognizer.
// The paragraph classifier and the MutableIterator adapter are not ported in this first slice;
// they are deliberately not approximated here.

using System;

namespace Tesseract.CCMain;

/// <summary>Paragraph detection helpers (paragraphs.cpp).</summary>
internal static class Paragraphs
{
    // paragraphs.cpp: IsLatinLetter.
    private static bool IsLatinLetter(int ch)
    {
        return (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z');
    }

    // paragraphs.cpp: SkipChars(const char*, const char*).
    private static int SkipChars(string word, int position, string toskip)
    {
        while (position < word.Length && toskip.IndexOf(word[position], StringComparison.Ordinal) >= 0)
        {
            ++position;
        }
        return position;
    }

    // paragraphs.cpp: SkipChars(const char*, bool (*)(int)).
    private static int SkipChars(string word, int position, Func<int, bool> skip)
    {
        while (position < word.Length && skip(word[position]))
        {
            ++position;
        }
        return position;
    }

    // paragraphs.cpp: SkipOne.
    private static int SkipOne(string word, int position, string toskip)
    {
        if (position < word.Length && toskip.IndexOf(word[position], StringComparison.Ordinal) >= 0)
        {
            return position + 1;
        }
        return position;
    }

    // paragraphs.cpp: LikelyListNumeral.
    private static bool LikelyListNumeral(string word)
    {
        const string kRomans = "ivxlmdIVXLMD";
        const string kDigits = "012345789";
        const string kOpen = "[{(";
        const string kSep = ":;-.,";
        const string kClose = "]})";

        int num_segments = 0;
        int position = 0;
        while (position < word.Length && num_segments < 3)
        {
            int numeral_start = SkipOne(word, SkipOne(word, position, kOpen), kOpen);
            int numeral_end = SkipChars(word, numeral_start, kRomans);
            if (numeral_end == numeral_start)
            {
                numeral_end = SkipChars(word, numeral_start, kDigits);
                if (numeral_end == numeral_start)
                {
                    numeral_end = SkipChars(word, numeral_start, IsLatinLetter);
                    if (numeral_end - numeral_start != 1)
                    {
                        break;
                    }
                }
            }

            ++num_segments;
            position = SkipChars(word, SkipChars(word, numeral_end, kClose), kSep);
            if (position == numeral_end)
            {
                break;
            }
        }
        return position == word.Length;
    }

    // paragraphs.cpp: LikelyListMark.
    private static bool LikelyListMark(string word)
    {
        const string kListMarks = "0Oo*.,+.";
        return word.Length == 1 && kListMarks.IndexOf(word[0], StringComparison.Ordinal) >= 0;
    }

    // paragraphs.cpp: AsciiLikelyListItem.
    internal static bool AsciiLikelyListItem(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return LikelyListMark(word) || LikelyListNumeral(word);
    }
}
